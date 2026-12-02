using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Padglow;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

/// <summary>One bar of the 10-step battery meter.</summary>
public sealed record Segment(Brush Fill, bool Pulse);

/// <summary>One of the five player LEDs under the touchpad.</summary>
public sealed record LedDot(Brush Fill);

/// <summary>One player-light pattern in the colour menu.</summary>
public sealed record LightsChoice(int Count, string Label, IReadOnlyList<LedDot> Leds, bool IsCurrent);

/// <summary>Colours derived from a controller's identity colour, per theme.</summary>
internal static class Tints
{
    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    /// <summary>Cards are neutral: red and green are kept for status only.</summary>
    public static Color Card(bool connected) => Theme.IsDark
        ? (connected ? Color.FromRgb(0x22, 0x22, 0x26) : Color.FromRgb(0x1A, 0x1A, 0x1D))
        : (connected ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0xEC, 0xE9, 0xE3));

    public static Color EmptySegment => Theme.IsDark ? Color.FromRgb(0x36, 0x36, 0x3B) : Color.FromRgb(0xE2, 0xDE, 0xD6);

    /// <summary>Grey used for the parts of a controller that is off.</summary>
    public static Color Off => Theme.IsDark ? Color.FromRgb(0x5A, 0x58, 0x55) : Color.FromRgb(0xA9, 0xA5, 0x9D);

    /// <summary>Battery bar colour: status only (plain, green while charging or full, red when low).</summary>
    public static Color Bar(bool connected, ChargeState charge, bool low) =>
        !connected ? Off
        : low ? Low
        : charge is ChargeState.Charging or ChargeState.Full ? (Theme.IsDark ? Color.FromRgb(0x5B, 0xD1, 0x7F) : Color.FromRgb(0x2E, 0x9B, 0x55))
        : LedOn;

    public static Color Low => Theme.IsDark ? Color.FromRgb(0xFF, 0x6B, 0x57) : Color.FromRgb(0xD9, 0x44, 0x2B);
    public static Color LedOn => Theme.IsDark ? Color.FromRgb(0xF2, 0xF0, 0xEC) : Color.FromRgb(0x1C, 0x1B, 0x19);
    public static Color LedOff => Theme.IsDark ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x26, 0x00, 0x00, 0x00);
}

/// <summary>One controller card. Only raises change notifications when a value actually changes.</summary>
public sealed class PadViewModel : Observable
{
    private static readonly byte[] PlayerPatterns = { 0x04, 0x0A, 0x15, 0x1B, 0x1F };

    private readonly Action _save;
    private string _name;
    private string _visualKey = "";
    private SolidColorBrush _identityBrush = Brushes.Gray;
    private Color _identityColor = Colors.Gray;
    private SolidColorBrush _cardBrush = Brushes.White;
    private SolidColorBrush _illustrationBrush = Brushes.Gray;
    private IReadOnlyList<Segment> _segments = Array.Empty<Segment>();
    private IReadOnlyList<LedDot> _leds = Array.Empty<LedDot>();
    private bool _isConnected, _isActive, _isCharging, _isFull, _isLow, _hasBattery;
    private string _batteryNumber = "", _statusText = "", _statusGlyph = "", _caption = "", _subtitle = "", _linkGlyph = "";

    internal PadViewModel(PadState state, Action save)
    {
        Id = state.Id;
        Record = state.Record;
        _save = save;
        _name = Record.Name;
        Update(state, DateTime.UtcNow);
    }

    public string Id { get; }
    internal PadRecord Record { get; }

    public string Name
    {
        get => _name;
        set
        {
            var text = (value ?? "").Trim();
            if (text.Length == 0 || text == _name)
            {
                Raise(); // put the old name back in the box
                return;
            }
            _name = text;
            Record.Name = text;
            _save();
            Raise();
        }
    }

    public int Slot => Record.Slot;
    public SolidColorBrush IdentityBrush { get => _identityBrush; private set => Set(ref _identityBrush, value); }
    public Color IdentityColor { get => _identityColor; private set => Set(ref _identityColor, value); }
    public SolidColorBrush CardBrush { get => _cardBrush; private set => Set(ref _cardBrush, value); }
    /// <summary>The controller drawing's shell: its real colour if set, otherwise the padglow colour.</summary>
    public SolidColorBrush IllustrationBrush { get => _illustrationBrush; private set => Set(ref _illustrationBrush, value); }
    private SolidColorBrush _detailBrush = Brushes.Transparent;
    /// <summary>Sticks, buttons and d-pad (dark, like the real controller).</summary>
    public SolidColorBrush DetailBrush { get => _detailBrush; private set => Set(ref _detailBrush, value); }
    private SolidColorBrush _lightBrush = Brushes.Transparent;
    /// <summary>The drawing's light (touchpad area): the padglow colour, dark when the controller is off.</summary>
    public SolidColorBrush LightBrush { get => _lightBrush; private set => Set(ref _lightBrush, value); }
    public IReadOnlyList<Segment> Segments { get => _segments; private set => Set(ref _segments, value); }
    public IReadOnlyList<LedDot> PlayerLeds { get => _leds; private set => Set(ref _leds, value); }

    public bool IsConnected { get => _isConnected; private set { if (Set(ref _isConnected, value)) Raise(nameof(CanForget)); } }
    public bool CanForget => !_isConnected;
    /// <summary>True for a moment after any button press: used to animate the card.</summary>
    public bool IsActive { get => _isActive; private set => Set(ref _isActive, value); }
    public bool IsCharging { get => _isCharging; private set => Set(ref _isCharging, value); }
    public bool IsFull { get => _isFull; private set => Set(ref _isFull, value); }
    public bool IsLow { get => _isLow; private set => Set(ref _isLow, value); }
    public bool HasBattery { get => _hasBattery; private set => Set(ref _hasBattery, value); }
    public string BatteryNumber { get => _batteryNumber; private set => Set(ref _batteryNumber, value); }
    private string _approx = "";
    /// <summary>"~" because the controller only reports 10% steps.</summary>
    public string Approx { get => _approx; private set => Set(ref _approx, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public string StatusGlyph { get => _statusGlyph; private set => Set(ref _statusGlyph, value); }
    /// <summary>Small right-aligned note under the meter ("next bar in ~6 min").</summary>
    public string Caption { get => _caption; private set => Set(ref _caption, value); }
    public string Subtitle { get => _subtitle; private set => Set(ref _subtitle, value); }
    private string _qualityText = "", _qualityDetails = "";
    private int _qualityLevel = -1;
    /// <summary>"4.0 ms latency · steady" (empty when off).</summary>
    public string QualityText { get => _qualityText; private set => Set(ref _qualityText, value); }
    public string QualityDetails { get => _qualityDetails; private set => Set(ref _qualityDetails, value); }
    private string _qualityShort = "", _qualityGlyph = "";
    /// <summary>"7 ms" for the compact card line.</summary>
    public string QualityShort { get => _qualityShort; private set => Set(ref _qualityShort, value); }
    /// <summary>Signal-bars icon for the compact card line.</summary>
    public string QualityGlyph { get => _qualityGlyph; private set => Set(ref _qualityGlyph, value); }
    /// <summary>-1 unknown, 0 steady, 1 a bit choppy, 2 choppy.</summary>
    public int QualityLevel { get => _qualityLevel; private set => Set(ref _qualityLevel, value); }
    public string LinkGlyph { get => _linkGlyph; private set => Set(ref _linkGlyph, value); }

    private SolidColorBrush? _bodyBrush;
    private string _bodyName = "";
    /// <summary>The controller's shell colour for the small dot on its icon (null = not set).</summary>
    public SolidColorBrush? BodyBrush { get => _bodyBrush; private set => Set(ref _bodyBrush, value); }
    public bool HasBody => _bodyBrush is not null;
    public string BodyName { get => _bodyName; private set => Set(ref _bodyName, value); }

    public void SetBody(string key)
    {
        Record.Body = key;
        _save();
        _visualKey = "";
    }

    public void SetColour(Color colour)
    {
        Record.Color = System.Drawing.Color.FromArgb(255, colour.R, colour.G, colour.B).ToArgb();
        _save();
        _visualKey = ""; // force redraw
    }

    internal void Update(PadState s, DateTime now)
    {
        if (Record.Name != _name)
        {
            _name = Record.Name;
            Raise(nameof(Name));
        }

        bool connected = s.Connected;
        int level = s.Level;
        var charge = s.Charge;
        var estimate = ChargeEstimate.For(s, now);

        IsConnected = connected;
        IsActive = connected && now - s.LastInputUtc < TimeSpan.FromMilliseconds(700);
        HasBattery = level >= 0;
        IsCharging = connected && charge == ChargeState.Charging;
        IsFull = connected && charge == ChargeState.Full;
        IsLow = connected && charge == ChargeState.Discharging && level is >= 0 and <= 1;
        BatteryNumber = level < 0 ? "–" : level >= 10 ? "100" : (level * 10 + 5).ToString();
        Approx = ""; // the 10-bar meter already shows that battery comes in 10% steps

        UpdateVisuals(connected, level, charge);

        if (!connected)
        {
            StatusGlyph = ""; // power
            StatusText = s.LastSeenUtc == default ? "Off" : $"Off · seen {Ago(s.LastSeenUtc, now)}";
            Caption = "press PS to wake";
        }
        else
        {
            switch (charge)
            {
                case ChargeState.Charging when estimate is { ToppingOff: true } e:
                    StatusGlyph = "";
                    StatusText = $"Topping off · ~{ChargeEstimate.Format(e.Full)}";
                    Caption = "";
                    break;
                case ChargeState.Charging when estimate is { } e:
                    StatusGlyph = "";
                    StatusText = $"Full in ~{ChargeEstimate.Format(e.Full)}";
                    Caption = $"+10% in ~{ChargeEstimate.Format(e.NextStep)}";
                    break;
                case ChargeState.Full:
                    StatusGlyph = "";
                    StatusText = "Fully charged";
                    Caption = "";
                    break;
                case ChargeState.Discharging when level is >= 0 and <= 1:
                    StatusGlyph = "";
                    StatusText = "Low · plug in soon";
                    Caption = "";
                    break;
                case ChargeState.Discharging:
                    StatusGlyph = "";
                    StatusText = "On battery";
                    Caption = "";
                    break;
                case ChargeState.Error:
                    StatusGlyph = "";
                    StatusText = "Charging problem";
                    Caption = "try another cable";
                    break;
                default:
                    StatusGlyph = "";
                    StatusText = "Reading battery…";
                    Caption = "";
                    break;
            }
        }

        Subtitle = connected ? PadState.LinkText(s.Link) : s.Model;
        var q = connected ? s.Quality : null;
        QualityText = q is null ? (connected ? "measuring…" : "") : q.Short;
        QualityShort = q is null ? (connected ? "…" : "") : $"{q.IntervalMs:0} ms";
        // Segoe signal bars (1–5), more bars = better connection.
        QualityGlyph = q is null ? "" : q.Score switch
        {
            >= 90 => "",
            >= 80 => "",
            >= 55 => "",
            >= 30 => "",
            _ => "",
        };
        QualityDetails = q?.Details ?? "Measuring the connection…";
        QualityLevel = q?.Level ?? -1;
        LinkGlyph = !connected ? "" : s.Link == LinkType.Usb ? "" : "";
    }

    private void UpdateVisuals(bool connected, int level, ChargeState charge)
    {
        string key = $"{Record.Color}|{Theme.IsDark}|{connected}|{level}|{charge}|{Record.ShownLights}|{Record.Body}";
        if (key == _visualKey) return;
        _visualKey = key;

        var body = BodyColours.Find(Record.Body);
        var shell = body is null ? (Color?)null : Color.FromRgb(body.Colour.R, body.Colour.G, body.Colour.B);
        BodyBrush = shell is null ? null : Tints.Frozen(shell.Value);
        BodyName = body is null ? "Set its real colour from the colour menu" : $"{body.Name} controller";
        Raise(nameof(HasBody));

        var c = System.Drawing.Color.FromArgb(Record.Color);
        var id = Color.FromRgb(c.R, c.G, c.B);
        IdentityColor = id;
        IdentityBrush = Tints.Frozen(id);
        CardBrush = Tints.Frozen(Tints.Card(connected));
        // The drawing mirrors the real controller: its shell in the controller's real colour (if set),
        // and its light (touchpad / light bar) in the padglow colour, dark when the controller is off.
        var neutralOff = Tints.Off;
        IllustrationBrush = Tints.Frozen(shell is { } s
            ? (connected ? s : Tints.Mix(s, neutralOff, 0.45))
            : (connected ? id : neutralOff));
        DetailBrush = Tints.Frozen(connected
            ? Color.FromRgb(0x2A, 0x2B, 0x31)
            : (Theme.IsDark ? Color.FromRgb(0x33, 0x33, 0x38) : Color.FromRgb(0x8F, 0x8B, 0x84)));
        LightBrush = Tints.Frozen(!connected
            ? (Theme.IsDark ? Color.FromRgb(0x2A, 0x2A, 0x2E) : Color.FromRgb(0xC9, 0xC5, 0xBD))
            : shell is null ? Tints.Mix(id, Colors.White, 0.55) : id);

        bool low = connected && charge == ChargeState.Discharging && level is >= 0 and <= 1;
        var filled = Tints.Frozen(Tints.Bar(connected, charge, low));
        var empty = Tints.Frozen(Tints.EmptySegment);
        int bars = level < 0 ? 0 : Math.Clamp(level, 0, 10);
        if (bars == 0 && level >= 0) bars = 1; // 0–9% still shows a sliver
        bool charging = connected && charge == ChargeState.Charging;
        Segments = Enumerable.Range(0, 10)
            .Select(i => new Segment(i < bars ? filled : (charging && i == bars ? filled : empty), charging && i == bars))
            .ToList();

        PlayerLeds = Leds(Record.ShownLights, connected);
    }

    private static List<LedDot> Leds(int lights, bool lit)
    {
        byte pattern = PlayerPatterns[lights - 1];
        var on = Tints.Frozen(lit ? Tints.LedOn : Tints.LedOff);
        var off = Tints.Frozen(Tints.LedOff);
        return Enumerable.Range(0, 5).Select(i => new LedDot((pattern & (1 << i)) != 0 ? on : off)).ToList();
    }

    /// <summary>The five player-light patterns for the colour menu, with the current one marked.</summary>
    internal List<LightsChoice> LightsChoices() => Enumerable.Range(1, 5)
        .Select(n => new LightsChoice(n, n == 1 ? "1 light" : $"{n} lights", Leds(n, true), n == Record.ShownLights))
        .ToList();

    /// <summary>Picks the player lights (1–5), or 0 to follow the controller's number.</summary>
    public void SetLights(int lights)
    {
        Record.Lights = lights;
        _save();
        _visualKey = "";
    }

    private static string Ago(DateTime utc, DateTime now)
    {
        var span = now - utc;
        if (span < TimeSpan.FromMinutes(1)) return "just now";
        if (span < TimeSpan.FromHours(1)) return $"{(int)span.TotalMinutes} min ago";
        if (span < TimeSpan.FromDays(1)) return $"{(int)span.TotalHours} h ago";
        return utc.ToLocalTime().ToString("d MMM");
    }
}

/// <summary>The whole window: ordered cards, summary, settings.</summary>
public sealed class MainViewModel : Observable
{
    private readonly Store _store;
    private string _summary = "";
    private bool _isEmpty = true;
    private string _problem = "";
    private bool _hasProblem;
    private bool _startWithWindows = Startup.IsEnabled();

    internal MainViewModel(Store store) => _store = store;

    public ObservableCollection<PadViewModel> Pads { get; } = new();
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }
    public string Problem { get => _problem; private set => Set(ref _problem, value); }
    public bool HasProblem { get => _hasProblem; private set => Set(ref _hasProblem, value); }

    public bool ShowChargeTip
    {
        get => !_store.Settings.ChargeTipDismissed;
        set
        {
            _store.Settings.ChargeTipDismissed = !value;
            Save();
            Raise();
        }
    }

    public bool HideWhenIdle
    {
        get => _store.Settings.HideWhenIdle;
        set
        {
            if (_store.Settings.HideWhenIdle == value) return;
            _store.Settings.HideWhenIdle = value;
            Save();
            Raise();
        }
    }

    public bool BatteryAlerts
    {
        get => _store.Settings.BatteryAlerts;
        set
        {
            if (_store.Settings.BatteryAlerts == value) return;
            _store.Settings.BatteryAlerts = value;
            Save();
            Raise();
        }
    }

    public bool ShowPopups
    {
        get => _store.Settings.ShowPopups;
        set
        {
            if (_store.Settings.ShowPopups == value) return;
            _store.Settings.ShowPopups = value;
            Save();
            Raise();
        }
    }

    public bool SyncLights
    {
        get => _store.Settings.SyncLights;
        set
        {
            if (_store.Settings.SyncLights == value) return;
            _store.Settings.SyncLights = value;
            Save();
            Raise();
        }
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (_startWithWindows == value) return;
            Startup.Set(value);
            _startWithWindows = value;
            Raise();
        }
    }

    public void ReloadStartup()
    {
        bool enabled = Startup.IsEnabled();
        if (enabled == _startWithWindows) return;
        _startWithWindows = enabled;
        Raise(nameof(StartWithWindows));
    }

    internal void Refresh(IReadOnlyList<PadState> states, string? problem)
    {
        var now = DateTime.UtcNow;
        var ordered = states.OrderByDescending(s => s.Connected).ThenBy(s => s.Record.Slot).ToList();

        for (int i = Pads.Count - 1; i >= 0; i--)
            if (!ordered.Any(s => s.Id == Pads[i].Id)) Pads.RemoveAt(i);

        for (int i = 0; i < ordered.Count; i++)
        {
            var state = ordered[i];
            int index = IndexOf(state.Id);
            if (index < 0)
            {
                Pads.Insert(i, new PadViewModel(state, Save));
            }
            else
            {
                if (index != i) Pads.Move(index, i);
                Pads[i].Update(state, now);
            }
        }

        int on = ordered.Count(s => s.Connected);
        int off = ordered.Count - on;
        Summary = ordered.Count == 0 ? "looking for controllers"
            : off == 0 ? $"{on} on"
            : on == 0 ? $"{off} off"
            : $"{on} on · {off} off";
        IsEmpty = ordered.Count == 0;
        Problem = problem ?? "";
        HasProblem = problem is not null;
    }

    private int IndexOf(string id)
    {
        for (int i = 0; i < Pads.Count; i++)
            if (Pads[i].Id == id) return i;
        return -1;
    }

    private void Save()
    {
        _store.MarkDirty();
        _store.SaveIfDirty();
    }
}
