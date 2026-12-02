using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace Padglow;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--dump") return Dump(args[1]);
        if (args.Length >= 2 && args[0] == "--write-icon")
        {
            IconRenderer.WriteAppIco(args[1]);
            return 0;
        }
        if (args.Length >= 3 && args[0] == "--preview")
            return Preview.Render(args[1], dark: args[2] == "dark", target: args.Length >= 4 ? args[3] : "window");
        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
        if (args.Length >= 1 && args[0] == "--buzz")
        {
            // Diagnostic: buzz every connected controller once, one after another.
            var manager = new PadManager(new Store());
            manager.ScanOnce();
            Thread.Sleep(800);
            foreach (var pad in manager.Snapshot().Where(p => p.Connected).OrderBy(p => p.Record.Slot))
            {
                manager.Identify(pad.Id);
                Thread.Sleep(1300);
            }
            manager.Dispose();
            return 0;
        }

        using var mutex = new Mutex(true, @"Local\padglow-instance", out bool firstInstance);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\padglow-show");
        if (!firstInstance)
        {
            showSignal.Set(); // bring the running copy's window up instead
            return 0;
        }

        System.Windows.Forms.Application.EnableVisualStyles(); // tray menu styling
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Initialize(app);
        _ = new PadglowHost(app, startHidden: args.Contains("--tray"), showSignal);
        app.Run();
        GC.KeepAlive(mutex);
        return 0;
    }

    /// <summary>Diagnostic: scan once, wait for reports, write what was found as JSON. Saves nothing.</summary>
    private static int Dump(string path)
    {
        var store = new Store();
        PadReader.CaptureRaw = true;
        var manager = new PadManager(store) { Diagnostics = new List<string>() };
        manager.ScanOnce();
        Thread.Sleep(1000);
        manager.SyncLights(force: true);
        Thread.Sleep(3000); // long enough for a connection-quality measurement
        var pads = manager.Snapshot().Select(p => new
        {
            id = p.MacDisplay,
            name = p.Record.Name,
            slot = p.Record.Slot,
            model = p.Model,
            connected = p.Connected,
            link = p.Link.ToString(),
            battery = p.Battery,
            level = p.Level,
            rawLevel = p.RawLevel,
            latencyMs = p.Quality is null ? (double?)null : Math.Round(p.Quality.IntervalMs, 2),
            jitterMs = p.Quality is null ? (double?)null : Math.Round(p.Quality.JitterMs, 2),
            lossPercent = p.Quality is null ? (double?)null : Math.Round(p.Quality.LossPercent, 2),
            charge = p.Charge.ToString(),
            colour = $"#{p.Record.Color & 0xFFFFFF:X6}",
            lastInputSecondsAgo = p.LastInputUtc == default ? (double?)null : Math.Round((DateTime.UtcNow - p.LastInputUtc).TotalSeconds, 1),
        });
        File.WriteAllText(path, JsonSerializer.Serialize(
            new { problem = manager.Problem, pads, lights = manager.LightsReport(), log = manager.Diagnostics, raw = PadReader.LastRawHex },
            new JsonSerializerOptions { WriteIndented = true }));
        manager.Dispose();
        return 0;
    }
}

/// <summary>Owns the controller scanner, the tray icon, the flyout, the pop-ups and the (lazily created) window.</summary>
internal sealed class PadglowHost
{
    private static readonly TimeSpan ConnectSettle = TimeSpan.FromSeconds(3);

    private readonly Application _app;
    private readonly Store _store = new();
    private readonly PadManager _manager;
    private readonly TrayManager _tray;
    private readonly DispatcherTimer _timer;
    private readonly DateTime _startedUtc = DateTime.UtcNow;
    private readonly Dictionary<string, bool> _wasConnected = new();
    private readonly Dictionary<string, DateTime> _pendingConnect = new();
    private readonly Dictionary<string, bool> _lowWarned = new();
    private readonly Dictionary<string, bool> _wasCharging = new();
    private readonly Dictionary<string, int> _alertLevel = new();
    private MainWindow? _window;
    private FlyoutWindow? _flyout;
    private ToastWindow? _toast;
    private AlertWindow? _alert;

    // Battery alert thresholds, as controller levels (each level is a 10% step).
    private static readonly (int Level, string Caption)[] AlertThresholds =
    {
        (4, "below 50%"),
        (2, "below 30%"),
        (1, "below 20% · plug in soon"),
        (0, "below 10% · plug in now"),
    };
    private int _ticks;

    public PadglowHost(Application app, bool startHidden, EventWaitHandle showSignal)
    {
        _app = app;
        _manager = new PadManager(_store);
        _tray = new TrayManager();
        _tray.OpenRequested += ShowWindow;
        _tray.FlyoutRequested += ToggleFlyout;
        _tray.ExitRequested += Exit;

        new Thread(() =>
        {
            while (showSignal.WaitOne())
            {
                try { _app.Dispatcher.BeginInvoke(new Action(ShowWindow)); }
                catch (Exception) { return; }
            }
        }) { IsBackground = true, Name = "padglow-show" }.Start();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) =>
        {
            var pads = _manager.Snapshot();
            _tray.Update(pads, _store.Settings.HideWhenIdle);
            DetectEvents(pads);
            if (++_ticks % 60 == 0)
            {
                // Every 30 s: battery readings and learned charge speeds change in the background.
                _store.MarkDirty();
                _store.SaveIfDirty();
            }
        };
        _timer.Start();
        _manager.Start();
        _tray.Update(_manager.Snapshot(), _store.Settings.HideWhenIdle);

        if (!startHidden) ShowWindow();
    }

    private void ShowWindow()
    {
        _window ??= new MainWindow(_manager, _store);
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void ToggleFlyout()
    {
        if (_flyout is null)
        {
            _flyout = new FlyoutWindow(_manager, _store);
            _flyout.OpenFullRequested += ShowWindow;
        }
        _flyout.Toggle();
    }

    /// <summary>Turns state changes into pop-ups: connected, battery low, fully charged.</summary>
    private void DetectEvents(IReadOnlyList<PadState> pads)
    {
        var now = DateTime.UtcNow;
        bool startup = now - _startedUtc < TimeSpan.FromSeconds(4); // pads already on when padglow starts
        foreach (var pad in pads)
        {
            bool on = pad.Connected;
            bool was = _wasConnected.GetValueOrDefault(pad.Id);
            _wasConnected[pad.Id] = on;
            if (!on)
            {
                _pendingConnect.Remove(pad.Id);
                _alertLevel.Remove(pad.Id);
                continue;
            }

            // In-game alerts: fire once when the (smoothed) level drops past a threshold.
            if (pad.Level >= 0)
            {
                if (_alertLevel.TryGetValue(pad.Id, out int previous) && pad.Charge == ChargeState.Discharging && pad.Level < previous)
                {
                    var crossed = AlertThresholds.Where(t => t.Level >= pad.Level && t.Level < previous)
                                                 .OrderBy(t => t.Level).FirstOrDefault();
                    if (crossed.Caption is not null) Alert(pad, crossed.Caption);
                }
                _alertLevel[pad.Id] = pad.Level;
            }

            if (!was && !startup) _pendingConnect[pad.Id] = now;
            // Wait for the first battery reading so the pop-up shows real numbers.
            if (_pendingConnect.TryGetValue(pad.Id, out var since) && (pad.RawLevel >= 0 || now - since > ConnectSettle))
            {
                _pendingConnect.Remove(pad.Id);
                Pop(ToastKind.Connected, pad);
            }

            if (pad.Charge == ChargeState.Discharging && pad.Level is >= 0 and <= 1)
            {
                if (!_lowWarned.GetValueOrDefault(pad.Id))
                {
                    _lowWarned[pad.Id] = true;
                    // With in-game alerts on, the top-right alert already covers "low".
                    if (!startup && !_store.Settings.BatteryAlerts) Pop(ToastKind.Low, pad);
                }
            }
            else if (pad.Charge is ChargeState.Charging or ChargeState.Full)
            {
                _lowWarned[pad.Id] = false;
            }

            if (pad.Charge == ChargeState.Charging) _wasCharging[pad.Id] = true;
            else if (pad.Charge == ChargeState.Full && _wasCharging.GetValueOrDefault(pad.Id))
            {
                _wasCharging[pad.Id] = false;
                Pop(ToastKind.Full, pad);
            }
            else if (pad.Charge == ChargeState.Discharging) _wasCharging[pad.Id] = false;
        }
    }

    private void Alert(PadState pad, string caption)
    {
        if (!_store.Settings.BatteryAlerts) return;
        _alert ??= new AlertWindow();
        _alert.Push(pad, caption);
    }

    private void Pop(ToastKind kind, PadState pad)
    {
        if (!_store.Settings.ShowPopups) return;
        if (_toast is null)
        {
            _toast = new ToastWindow();
            _toast.Clicked += ShowWindow;
        }
        _toast.Push(kind, pad);
    }

    private void Exit()
    {
        _timer.Stop();
        _store.MarkDirty();
        _store.SaveIfDirty();
        _manager.Dispose();
        _tray.Dispose();
        _flyout?.Close();
        _toast?.Close();
        _alert?.Close();
        _window?.CloseForExit();
        _app.Shutdown();
    }
}
