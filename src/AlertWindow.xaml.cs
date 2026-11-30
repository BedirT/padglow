using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Padglow;

public sealed class AlertItem
{
    internal AlertItem(PadViewModel pad, string caption)
    {
        Pad = pad;
        Caption = caption;
    }

    public PadViewModel Pad { get; }
    public string Caption { get; }
}

/// <summary>
/// In-game battery alert: a translucent pill in the top-right corner that slides in, stays ~3 s and fades.
/// Click-through and never focused, so it doesn't interrupt play. Alerts queue if several arrive at once.
/// </summary>
public partial class AlertWindow : Window
{
    private static readonly TimeSpan VisibleFor = TimeSpan.FromSeconds(3.2);
    private const double MaxOpacity = 0.9;

    private readonly Queue<AlertItem> _queue = new();
    private readonly DispatcherTimer _hideTimer;
    private bool _showing;

    public AlertWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = VisibleFor };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            FadeOut();
        };
        SizeChanged += (_, _) => PlaceTopRight();
        SourceInitialized += (_, _) => NativeWindow.MakeToolWindow(this, noActivate: true, clickThrough: true);
        if (Preview.Rendering)
        {
            Left = -30000;
            Top = -30000;
        }
    }

    internal void Push(PadState state, string caption)
    {
        _queue.Enqueue(new AlertItem(new PadViewModel(state, () => { }), caption));
        if (!_showing) ShowNext();
    }

    private void ShowNext()
    {
        if (_queue.Count == 0)
        {
            _showing = false;
            Hide();
            return;
        }
        _showing = true;
        DataContext = _queue.Dequeue();
        if (!IsVisible) Show();
        PlaceTopRight();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, MaxOpacity, TimeSpan.FromMilliseconds(160)));
        Slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        _hideTimer.Start();
    }

    private void FadeOut()
    {
        var fade = new DoubleAnimation(MaxOpacity, 0, TimeSpan.FromMilliseconds(350));
        fade.Completed += (_, _) => ShowNext();
        BeginAnimation(OpacityProperty, fade);
    }

    private void PlaceTopRight()
    {
        if (Preview.Rendering) return;
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth + 2;  // 14 px shadow margin → pill ~12 px from the edge
        Top = area.Top - 2;
    }

    /// <summary>Preview helper: show one alert fully, without animation.</summary>
    internal void ShowStatic(PadState state, string caption)
    {
        DataContext = new AlertItem(new PadViewModel(state, () => { }), caption);
        Opacity = MaxOpacity;
        Show();
    }
}
