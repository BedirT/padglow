using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Padglow;

public enum ToastKind { Connected, Low, Full }

public sealed class ToastItem
{
    internal ToastItem(ToastKind kind, PadViewModel pad, DateTime expiresUtc)
    {
        Kind = kind;
        Pad = pad;
        ExpiresUtc = expiresUtc;
    }

    public ToastKind Kind { get; }
    public PadViewModel Pad { get; }
    internal DateTime ExpiresUtc { get; }

    public string Headline => Kind switch
    {
        ToastKind.Connected => "Controller connected",
        ToastKind.Low => "Battery low",
        _ => "Fully charged",
    };

    public string Glyph => Kind switch
    {
        ToastKind.Connected => "",
        ToastKind.Low => "",
        _ => "",
    };
}

/// <summary>
/// Small corner pop-ups (connected / low / full). Never takes focus, so it won't pull you out of a game;
/// each one fades after a few seconds. Click to open Padglow.
/// </summary>
public partial class ToastWindow : Window
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);
    private readonly ObservableCollection<ToastItem> _items = new();
    private readonly DispatcherTimer _timer;

    public event Action? Clicked;

    public ToastWindow()
    {
        InitializeComponent();
        List.ItemsSource = _items;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Expire();
        SizeChanged += (_, _) => PlaceAboveTray();
        SourceInitialized += (_, _) => NativeWindow.MakeToolWindow(this, noActivate: true);
        if (Preview.Rendering)
        {
            Left = -30000;
            Top = -30000;
        }
    }

    internal void Push(ToastKind kind, PadState state)
    {
        var pad = new PadViewModel(state, () => { });
        _items.Insert(0, new ToastItem(kind, pad, DateTime.UtcNow + Lifetime));
        while (_items.Count > 3) _items.RemoveAt(_items.Count - 1);

        if (!IsVisible)
        {
            Opacity = 0;
            Show();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        }
        PlaceAboveTray();
        _timer.Start();
    }

    private void Expire()
    {
        var now = DateTime.UtcNow;
        for (int i = _items.Count - 1; i >= 0; i--)
            if (_items[i].ExpiresUtc <= now) _items.RemoveAt(i);
        if (_items.Count == 0) DismissAll();
    }

    private void DismissAll()
    {
        _timer.Stop();
        _items.Clear();
        BeginAnimation(OpacityProperty, null);
        Hide();
    }

    private void PlaceAboveTray()
    {
        if (Preview.Rendering) return;
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth + 6;
        Top = area.Bottom - ActualHeight + 6;
    }

    private void Item_Click(object sender, MouseButtonEventArgs e)
    {
        DismissAll();
        Clicked?.Invoke();
    }
}
