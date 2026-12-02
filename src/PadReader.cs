using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Padglow;

/// <summary>
/// Reads input reports from one DualSense HID interface on a background thread.
/// Report layout follows the Linux hid-playstation driver (public documentation of the DualSense protocol).
/// </summary>
internal sealed class PadReader : IDisposable
{
    private const int UsbInputLength = 64;
    private const int BluetoothInputLength = 78;
    private const byte FeatureCalibration = 0x05;  // reading it switches Bluetooth pads to full reports
    private const byte FeaturePairingInfo = 0x09;  // contains the controller's MAC address

    private readonly SafeFileHandle _handle;
    private readonly int _inputLength;
    private readonly int _featureLength;
    private readonly int _outputLength;
    private PadState? _state;
    private Action<PadReader>? _ended;
    private volatile bool _disposed;
    private bool _askedForFullReports;
    private DateTime _lastTouch;
    private readonly LinkQualityMeter _quality = new();

    // Light requests are queued here and written from the reader thread, between reads
    // (synchronous handles serialise I/O, so writing from another thread would wait on the read anyway).
    private volatile LightRequest? _pendingLights;
    private bool _lightsInitialised;
    private byte _outputSequence;

    private PadReader(string path, SafeFileHandle handle, Hid.HIDP_CAPS caps, bool edge)
    {
        Path = path;
        _handle = handle;
        _inputLength = caps.InputReportByteLength;
        _featureLength = caps.FeatureReportByteLength;
        _outputLength = caps.OutputReportByteLength;
        Model = edge ? "DualSense Edge" : "DualSense";
        Link = _inputLength == UsbInputLength ? LinkType.Usb
             : _inputLength == BluetoothInputLength || path.Contains("{00001124", StringComparison.OrdinalIgnoreCase) ? LinkType.Bluetooth
             : LinkType.Usb;
        Id = ResolveId();
    }

    public static bool CaptureRaw { get; set; }
    public static volatile string? LastRawHex;

    public string Path { get; }
    public PadState? State => _state;
    public string Id { get; }
    public string Model { get; }
    public LinkType Link { get; }

    public static PadReader? TryOpen(string path, bool edge, out string? problem, List<string>? log = null)
    {
        problem = null;
        log?.Add(path);
        var handle = Hid.Open(path, Hid.GENERIC_READ | Hid.GENERIC_WRITE);
        if (handle.IsInvalid)
        {
            log?.Add($"  read/write open failed: {Marshal.GetLastWin32Error()}");
            handle.Dispose();
            handle = Hid.Open(path, Hid.GENERIC_READ);
        }
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            log?.Add($"  read open failed: {error}");
            handle.Dispose();
            if (error is 5 or 32) // access denied / sharing violation
                problem = "A controller is locked by another app (DS4Windows exclusive mode or HidHide). " +
                          "Add padglow.exe to HidHide's allowed apps, or turn exclusive mode off.";
            return null;
        }

        var caps = Hid.GetCaps(handle);
        log?.Add(caps is null ? "  no caps" : $"  caps usage {caps.Value.UsagePage:X}/{caps.Value.Usage:X} in {caps.Value.InputReportByteLength} feat {caps.Value.FeatureReportByteLength}");
        if (caps is null || caps.Value.UsagePage != 0x01 || caps.Value.Usage != 0x05 || caps.Value.InputReportByteLength < UsbInputLength)
        {
            handle.Dispose();
            return null;
        }
        return new PadReader(path, handle, caps.Value, edge);
    }

    private string ResolveId()
    {
        if (_featureLength >= 7)
        {
            var buffer = new byte[_featureLength];
            buffer[0] = FeaturePairingInfo;
            if (Hid.HidD_GetFeature(_handle, buffer, buffer.Length))
            {
                // MAC is stored little-endian in bytes 1..6.
                var mac = $"{buffer[6]:X2}{buffer[5]:X2}{buffer[4]:X2}{buffer[3]:X2}{buffer[2]:X2}{buffer[1]:X2}";
                if (mac != "000000000000" && mac != "FFFFFFFFFFFF") return mac;
            }
        }

        var serial = Hid.GetSerial(_handle);
        if (serial is not null)
        {
            var hex = new string(serial.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
            if (hex.Length == 12) return hex;
        }

        // Last resort: stable per device path (changes if plugged into another port).
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(Path.ToUpperInvariant()));
        return "PATH" + Convert.ToHexString(hash, 0, 6);
    }

    public void Start(PadState state, Action<PadReader> ended)
    {
        _state = state;
        _ended = ended;
        var now = DateTime.UtcNow;
        if (Interlocked.Increment(ref state.ActiveReaders) == 1)
        {
            // Coming back after being off: let the smoother judge the first reading.
            state.FreshConnection = true;
            state.OfflineFor = state.LastSeenUtc == default ? TimeSpan.MaxValue : now - state.LastSeenUtc;
            state.PendingLevel = -1;
            state.RawLevel = -1; // no reading yet this connection
            state.Quality = null;
        }
        state.Link = Link;
        state.LastSeenUtc = now;
        state.ChargeStepStartUtc = default;
        state.ChargeStepObserved = false;
        new Thread(Run) { IsBackground = true, Name = "padglow-" + Id }.Start();
    }

    // ---- Lights ----------------------------------------------------------------------------

    private sealed record LightRequest(byte R, byte G, byte B, int Slot);

    /// <summary>Last lights we successfully wrote (colour ARGB, slot), for change detection.</summary>
    public (int Argb, int Slot)? LightsSent { get; private set; }
    public DateTime LightsSentUtc { get; private set; }
    public string? LightsError { get; private set; }

    /// <summary>Queue a light bar colour + player-LED pattern; written on the reader thread.</summary>
    public void RequestLights(int argb, int slot) =>
        _pendingLights = new LightRequest((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, slot);

    // "Which one is this?": a short buzz with the light bar flashing white, then back to normal.
    private long _identifyStartTicks, _identifyEndTicks;
    private bool _identifyActive;

    /// <summary>Buzz the controller for ~0.7 s and flash its light bar white.</summary>
    public void Identify()
    {
        _identifyStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        _identifyEndTicks = _identifyStartTicks + System.Diagnostics.Stopwatch.Frequency * 7 / 10;
    }

    private void RunIdentify()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!_identifyActive && _identifyStartTicks != 0 && now < _identifyEndTicks)
        {
            _identifyActive = true;
            WriteEffect(rumble: 200, white: true);
        }
        else if (_identifyActive && now >= _identifyEndTicks)
        {
            _identifyActive = false;
            _identifyStartTicks = 0;
            WriteEffect(rumble: 0, white: false);
            LightsSent = null; // let the light sync put its colour back straight away
        }
    }

    /// <summary>Rumble both motors (0 = stop) and optionally set the light bar white.</summary>
    private void WriteEffect(byte rumble, bool white)
    {
        bool bluetooth = Link == LinkType.Bluetooth;
        int length = bluetooth ? Math.Max(_outputLength, 78) : Math.Max(_outputLength, 48);
        var report = new byte[length];
        int common;
        if (bluetooth)
        {
            report[0] = 0x31;
            report[1] = (byte)((_outputSequence++ & 0x0F) << 4);
            report[2] = 0x10;
            common = 3;
        }
        else
        {
            report[0] = 0x02;
            common = 1;
        }
        report[common + 0] = 0x01 | 0x02; // valid_flag0: compatible vibration + haptics select
        report[common + 2] = rumble;      // right (light) motor
        report[common + 3] = rumble;      // left (heavy) motor
        if (white)
        {
            report[common + 1] = 0x04;    // valid_flag1: light bar
            report[common + 44] = 255;
            report[common + 45] = 255;
            report[common + 46] = 255;
        }
        if (bluetooth)
        {
            uint crc = Crc32.Compute(0xA2, report, 74);
            report[74] = (byte)crc;
            report[75] = (byte)(crc >> 8);
            report[76] = (byte)(crc >> 16);
            report[77] = (byte)(crc >> 24);
        }
        if (!Hid.WriteFile(_handle, report, report.Length, out _, IntPtr.Zero))
            Hid.HidD_SetOutputReport(_handle, report, report.Length);
    }

    // Player LED patterns used by the PS5 itself (5 LEDs under the touchpad).
    private static readonly byte[] PlayerPatterns = { 0x04, 0x0A, 0x15, 0x1B, 0x1F };

    private void WritePendingLights()
    {
        var request = _pendingLights;
        if (request is null) return;
        _pendingLights = null;

        bool bluetooth = Link == LinkType.Bluetooth;
        int length = bluetooth ? Math.Max(_outputLength, 78) : Math.Max(_outputLength, 48);
        var report = new byte[length];
        int common;
        if (bluetooth)
        {
            report[0] = 0x31;
            report[1] = (byte)((_outputSequence++ & 0x0F) << 4);
            report[2] = 0x10; // output tag
            common = 3;
        }
        else
        {
            report[0] = 0x02;
            common = 1;
        }

        report[common + 1] = 0x04 | 0x10; // valid_flag1: light bar + player indicator
        if (!_lightsInitialised)
        {
            // Release the light bar from its power-on animation so our colour sticks.
            report[common + 38] = 0x02; // valid_flag2: light bar setup
            report[common + 41] = 0x02; // light bar setup: light out
        }
        int slot = Math.Clamp(request.Slot, 1, PlayerPatterns.Length);
        report[common + 43] = (byte)(PlayerPatterns[slot - 1] | 0x20); // 0x20 = switch instantly
        report[common + 44] = request.R;
        report[common + 45] = request.G;
        report[common + 46] = request.B;

        if (bluetooth)
        {
            // Bluetooth output reports end with CRC32 over a 0xA2 seed byte + the first 74 bytes.
            uint crc = Crc32.Compute(0xA2, report, 74);
            report[74] = (byte)crc;
            report[75] = (byte)(crc >> 8);
            report[76] = (byte)(crc >> 16);
            report[77] = (byte)(crc >> 24);
        }

        bool ok = Hid.WriteFile(_handle, report, report.Length, out _, IntPtr.Zero)
                  || Hid.HidD_SetOutputReport(_handle, report, report.Length);
        if (ok)
        {
            _lightsInitialised = true;
            LightsSent = (unchecked((int)0xFF000000) | (request.R << 16) | (request.G << 8) | request.B, request.Slot);
            LightsSentUtc = DateTime.UtcNow;
            LightsError = null;
        }
        else
        {
            LightsError = $"write failed ({Marshal.GetLastWin32Error()})";
            LightsSentUtc = DateTime.UtcNow; // don't retry in a tight loop
        }
    }

    private void Run()
    {
        var buffer = new byte[_inputLength];
        try
        {
            while (!_disposed)
            {
                if (!Hid.ReadFile(_handle, buffer, buffer.Length, out int read, IntPtr.Zero) || read <= 0) break;
                Parse(buffer, read);
                if (_identifyStartTicks != 0) RunIdentify();
                else if (_pendingLights is not null) WritePendingLights();
            }
        }
        catch (Exception)
        {
            // Device vanished mid-read; treated as a disconnect below.
        }
        finally
        {
            var state = _state!;
            if (Interlocked.Decrement(ref state.ActiveReaders) == 0)
                state.Record.LastSeenUtc = DateTime.UtcNow;
            _handle.Dispose();
            _ended?.Invoke(this);
        }
    }

    private void Parse(byte[] report, int length)
    {
        var state = _state!;
        var now = DateTime.UtcNow;
        if (now - _lastTouch > TimeSpan.FromMilliseconds(500))
        {
            _lastTouch = now;
            state.LastSeenUtc = now;
            state.Link = Link;
        }

        int offset = -1;
        if (Link == LinkType.Bluetooth)
        {
            if (report[0] == 0x31) offset = 2;
            else if (report[0] == 0x01 && !_askedForFullReports)
            {
                // Pad is still sending the short Bluetooth report (no battery). Reading the
                // calibration feature report makes it switch to full reports.
                _askedForFullReports = true;
                RequestFeature(FeatureCalibration);
            }
        }
        else if (report[0] == 0x01)
        {
            offset = 1;
        }
        if (offset < 0 || length < offset + 53) return;
        if (CaptureRaw) LastRawHex = Convert.ToHexString(report, 0, Math.Min(length, offset + 56));

        // Connection quality: report timing + the controller's own 8-bit report counter (offset 6).
        if (_quality.Add(report[offset + 6]) is { } quality) state.Quality = quality;

        byte buttons0 = report[offset + 7]; // d-pad (low nibble, 8 = centred) + face buttons
        byte buttons1 = report[offset + 8]; // shoulders, triggers, create/options, stick clicks
        byte buttons2 = report[offset + 9]; // PS, touchpad, mute
        if ((buttons0 & 0x0F) != 8 || (buttons0 & 0xF0) != 0 || buttons1 != 0 || (buttons2 & 0x07) != 0)
            state.LastInputUtc = now;

        byte status = report[offset + 52];
        int rawLevel = Math.Min(status & 0x0F, 10);
        int chargeBits = status >> 4;
        var charge = chargeBits switch
        {
            0x0 => ChargeState.Discharging,
            0x1 => ChargeState.Charging,
            0x2 => ChargeState.Full,
            _ => ChargeState.Error,
        };
        state.RawLevel = rawLevel;
        int level = BatterySmoother.Next(state, rawLevel, charge, now);

        // First report after connecting while charging: start timing (we joined mid-step).
        if (charge == ChargeState.Charging && state.ChargeStepStartUtc == default)
        {
            state.ChargeStepStartUtc = now;
            state.ChargeStepObserved = false;
        }

        if (charge == state.Charge && level == state.Level) return;

        if (charge == ChargeState.Charging)
        {
            if (state.Charge == ChargeState.Charging && state.Level >= 0 && level == state.Level + 1)
            {
                // Watched a full 10% step happen: learn this controller's charging speed.
                if (state.ChargeStepObserved)
                {
                    double minutes = (now - state.ChargeStepStartUtc).TotalMinutes;
                    if (minutes is > 2 and < 180)
                        ChargeEstimate.Learn(state.Record, Link, minutes);
                }
                state.ChargeStepStartUtc = now;
                state.ChargeStepObserved = true;
            }
            else if (state.Charge != ChargeState.Charging)
            {
                state.ChargeStepStartUtc = now; // just plugged in
                state.ChargeStepObserved = false;
            }
        }
        else
        {
            state.ChargeStepStartUtc = default;
            state.ChargeStepObserved = false;
        }

        int battery = level < 0 ? -1 : level >= 10 ? 100 : level * 10 + 5;
        state.Level = level;
        state.Charge = charge;
        state.Battery = battery;
        state.Record.LastBattery = battery;
        state.Record.LastCharge = charge;
    }

    private void RequestFeature(byte id)
    {
        if (_featureLength <= 0) return;
        var buffer = new byte[_featureLength];
        buffer[0] = id;
        Hid.HidD_GetFeature(_handle, buffer, buffer.Length);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_state is null)
        {
            _handle.Dispose(); // never started
            return;
        }
        try { Hid.CancelIoEx(_handle, IntPtr.Zero); } catch (ObjectDisposedException) { }
    }
}
