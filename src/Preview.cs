using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Padglow;

/// <summary>
/// Development aid: renders the window with demo controllers to a PNG
/// (padglow.exe --preview out.png light|dark). Touches no real controllers and saves nothing.
/// </summary>
internal static class Preview
{
    /// <summary>True while rendering a preview: windows stay off-screen.</summary>
    public static bool Rendering { get; private set; }

    /// <summary>Three made-up antenna spots for previewing the signal test results.</summary>
    private static List<SignalTest> DemoSignalResults()
    {
        SignalResult R(string id, string name, string seat, double score, double ms, double loss) =>
            new() { PadId = id, PadName = name, Seat = seat, Score = score, LatencyMs = ms, JitterMs = 1, LossPercent = loss };
        var now = DateTime.UtcNow;
        return new List<SignalTest>
        {
            new() { Spot = "Behind the PC", TimeUtc = now.AddMinutes(-9), Results = { R("A1A1A1A1A1A1", "Main", "Left seat", 71, 6.8, 2.1), R("B2B2B2B2B2B2", "Guest", "Right seat", 52, 9.4, 4.6), R("C3C3C3C3C3C3", "Couch", "Floor", 80, 5.6, 1.0) } },
            new() { Spot = "Top of the shelf", TimeUtc = now.AddMinutes(-5), Results = { R("A1A1A1A1A1A1", "Main", "Left seat", 97, 4.1, 0), R("B2B2B2B2B2B2", "Guest", "Right seat", 92, 4.4, 0.3), R("C3C3C3C3C3C3", "Couch", "Floor", 95, 4.2, 0.1) } },
            new() { Spot = "Next to the TV", TimeUtc = now.AddMinutes(-2), Results = { R("A1A1A1A1A1A1", "Main", "Left seat", 94, 4.3, 0.2), R("B2B2B2B2B2B2", "Guest", "Right seat", 68, 6.9, 2.0), R("C3C3C3C3C3C3", "Couch", "Floor", 90, 4.6, 0.4) } },
        };
    }

    /// <param name="target">"window" (default), "flyout" or "toast".</param>
    public static int Render(string path, bool dark, string target = "window")
    {
        Rendering = true;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Initialize(app, forceDark: dark);
        var demo = new DemoSource();
        Window window;
        Brush backdrop;
        switch (target)
        {
            case "flyout":
                window = new FlyoutWindow(demo, new Store());
                backdrop = new SolidColorBrush(Color.FromRgb(0x5A, 0x6B, 0x7D)); // stand-in desktop
                break;
            case "signal":
                var signal = new SignalTestWindow(demo, new Store(), DemoSignalResults());
                signal.WarmUpForPreview();
                signal.ShowSpotsTab();
                signal.Height = 1500; // capture the whole page
                window = signal;
                backdrop = Brushes.Transparent;
                break;
            case "map":
                var demoMap = new RoomMap { AntennaCol = 1, AntennaRow = 0, Placed = { ["A1A1A1A1A1A1"] = new[] { 3, 3 } } };
                foreach (var (c, r, s) in new[] { (1, 1, 98.0), (3, 1, 93.0), (5, 2, 81.0), (6, 4, 58.0), (2, 3, 90.0), (7, 1, 70.0) })
                    demoMap.Cells.Add(new RoomMapCell { Col = c, Row = r, Score = s, LatencyMs = 4 + (100 - s) / 10, PadName = "Main" });
                var mapWindow = new SignalTestWindow(demo, new Store(), DemoSignalResults(), demoMap);
                mapWindow.WarmUpForPreview();
                mapWindow.ShowMapTab();
                mapWindow.Height = 1500; // capture the whole page
                window = mapWindow;
                backdrop = Brushes.Transparent;
                break;
            case "colours":
                window = new Window
                {
                    Content = new MainWindow(demo, new Store()).TakeColourMenuForPreview(),
                    SizeToContent = SizeToContent.WidthAndHeight,
                    WindowStyle = WindowStyle.None,
                };
                backdrop = Brushes.Gray;
                break;
            case "banner":
                window = Banner.Build(app, demo);
                backdrop = Brushes.Transparent;
                break;
            case "alert":
                var alert = new AlertWindow();
                alert.ShowStatic(demo.Snapshot()[1], "below 20% · plug in soon");
                window = alert;
                backdrop = new SolidColorBrush(Color.FromRgb(0x2B, 0x4A, 0x3A)); // stand-in game scene
                break;
            case "toast":
                var toast = new ToastWindow();
                var pads = demo.Snapshot();
                toast.Push(ToastKind.Low, pads[1]);
                toast.Push(ToastKind.Connected, pads[0]);
                window = toast;
                backdrop = new SolidColorBrush(Color.FromRgb(0x5A, 0x6B, 0x7D));
                break;
            default:
                window = new MainWindow(demo, new Store());
                backdrop = Brushes.Transparent;
                break;
        }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        if (target == "flyout") ((FlyoutWindow)window).ShowForPreview();
        else if (target != "alert") window.Show();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            // Main window: render its content. Floating windows (flyout, pop-ups, alert): render the whole
            // window, so their content keeps its offset inside the transparent shadow margin.
            Visual root = window is MainWindow ? (Visual)window.Content : window;
            double w = window is MainWindow ? ((FrameworkElement)window.Content).ActualWidth : window.ActualWidth;
            double h = window is MainWindow ? ((FrameworkElement)window.Content).ActualHeight : window.ActualHeight;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(backdrop, null, new Rect(0, 0, w, h));
                if (window.Background is SolidColorBrush { Color.A: > 0 } bg)
                    dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            }
            var bitmap = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(visual); // background first
            bitmap.Render(root);   // then the real layout, 1:1 (a VisualBrush would stretch to the drawn bounds)
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(path)) encoder.Save(file);
            if (window is MainWindow main) main.CloseForExit(); else window.Close();
            app.Shutdown();
        };
        timer.Start();
        app.Run();
        return 0;
    }
}

/// <summary>Four made-up controllers covering every state the card can show.</summary>
internal sealed class DemoSource : IPadSource
{
    private readonly List<PadState> _pads;

    public DemoSource()
    {
        var now = DateTime.UtcNow;
        var main = Make("A1A1A1A1A1A1", "Main", 1, 0, 7, ChargeState.Charging, LinkType.Usb, true, now);
        main.ChargeStepStartUtc = now.AddMinutes(-9);
        main.ChargeStepObserved = true;
        _pads = new List<PadState>
        {
            main,
            Make("B2B2B2B2B2B2", "Guest", 2, 1, 1, ChargeState.Discharging, LinkType.Bluetooth, true, now),
            Make("C3C3C3C3C3C3", "Couch", 3, 2, 10, ChargeState.Full, LinkType.Bluetooth, true, now),
            Make("D4D4D4D4D4D4", "Spare", 4, 3, 4, ChargeState.Discharging, LinkType.None, false, now.AddHours(-2)),
        };
        _pads[0].Quality = new LinkQuality(4.0, 0.6, 0);
        _pads[1].Quality = new LinkQuality(7.6, 5.2, 2.4);
        _pads[2].Quality = new LinkQuality(4.1, 0.9, 0.1);
        string[] bodies = { "white", "red", "white", "white" };
        for (int i = 0; i < _pads.Count; i++) _pads[i].Record.Body = bodies[i];
    }

    private static PadState Make(string id, string name, int slot, int colour, int level, ChargeState charge,
        LinkType link, bool connected, DateTime lastSeen)
    {
        var record = new PadRecord
        {
            Name = name,
            Slot = slot,
            Color = Store.Palette[colour].ToArgb(),
            Model = "DualSense",
            LastBattery = level >= 10 ? 100 : level * 10 + 5,
            LastCharge = charge,
            ChargeMinutesPerStep = 15,
            LastSeenUtc = lastSeen,
        };
        return new PadState(id, record)
        {
            Level = level,
            Charge = charge,
            Link = link,
            LastSeenUtc = lastSeen,
            ActiveReaders = connected ? 1 : 0,
        };
    }

    public List<PadState> Snapshot()
    {
        _pads[0].LastInputUtc = DateTime.UtcNow; // "Main" is being pressed
        return _pads.ToList();
    }

    public string? Problem => null;

    public void Forget(string id) { }

    public void Identify(string id) { }
}
