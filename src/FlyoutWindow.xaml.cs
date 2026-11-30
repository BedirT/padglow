using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Padglow;

/// <summary>Compact panel above the tray, like Windows' own battery/volume flyouts. Closes when it loses focus.</summary>
public partial class FlyoutWindow : Window
{
    private readonly IPadSource _source;
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;
    private DateTime _hiddenAtUtc;

    public event Action? OpenFullRequested;

    internal FlyoutWindow(IPadSource source, Store store)
    {
        _source = source;
        InitializeComponent();
        _vm = new MainViewModel(store);
        DataContext = _vm;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible;
        Deactivated += (_, _) => HideNow();
        SizeChanged += (_, _) => PlaceAboveTray();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideNow(); };
        SourceInitialized += (_, _) => NativeWindow.MakeToolWindow(this, noActivate: false);
    }

    private void Refresh() => _vm.Refresh(_source.Snapshot(), _source.Problem);

    public void Toggle()
    {
        if (IsVisible)
        {
            HideNow();
            return;
        }
        // Clicking the tray icon while open first deactivates (hides) us; don't reopen on that same click.
        if (DateTime.UtcNow - _hiddenAtUtc < TimeSpan.FromMilliseconds(350)) return;
        Refresh();
        Show();
        PlaceAboveTray();
        Activate();
    }

    internal void ShowForPreview()
    {
        Refresh();
        Show();
    }

    private void HideNow()
    {
        if (!IsVisible) return;
        Hide();
        _hiddenAtUtc = DateTime.UtcNow;
    }

    /// <summary>Bottom-right corner of the work area, 12 px from the edges (the window has an 18 px shadow margin).</summary>
    private void PlaceAboveTray()
    {
        if (Preview.Rendering) return;
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth + 6;
        Top = area.Bottom - ActualHeight + 6;
    }

    private void OpenFull_Click(object sender, RoutedEventArgs e)
    {
        HideNow();
        OpenFullRequested?.Invoke();
    }
}
