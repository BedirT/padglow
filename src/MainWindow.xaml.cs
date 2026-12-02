using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Padglow;

/// <summary>One shell colour choice in the colour popup.</summary>
public sealed record BodyChoice(string Key, string Name, SolidColorBrush Brush);

public partial class MainWindow : Window
{
    private readonly IPadSource _source;
    private readonly MainViewModel _vm;
    private readonly Store _store;
    private readonly DispatcherTimer _timer;
    private PadViewModel? _colourTarget;
    private bool _exiting;

    internal MainWindow(IPadSource source, Store store)
    {
        _source = source;
        _store = store;
        InitializeComponent();

        _vm = new MainViewModel(store);
        DataContext = _vm;
        PaletteList.ItemsSource = Store.Palette.Select(c => Tints.Frozen(Color.FromRgb(c.R, c.G, c.B))).ToList();
        BodyList.ItemsSource = BodyColours.All
            .Select(b => new BodyChoice(b.Key, b.Name, Tints.Frozen(Color.FromRgb(b.Colour.R, b.Colour.G, b.Colour.B))))
            .ToList();

        using (var icon = IconRenderer.AppIcon(64))
            Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _vm.ReloadStartup();
                Refresh();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };

        SourceInitialized += (_, _) => ApplyWindowStyle();
        Theme.Changed += OnThemeChanged;
        StateChanged += (_, _) => RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        PreviewMouseDown += CommitRenameOnOutsideClick;
        Refresh();
    }

    private void Refresh() => _vm.Refresh(_source.Snapshot(), _source.Problem);

    private void OnThemeChanged()
    {
        ApplyWindowStyle();
        Refresh(); // card tints are computed per theme
    }

    /// <summary>Real exit (from the tray menu). Normal closing only hides the window.</summary>
    public void CloseForExit()
    {
        _exiting = true;
        Theme.Changed -= OnThemeChanged;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            Keyboard.ClearFocus(); // commits a rename in progress
            Hide();
            _store.SaveIfDirty();
        }
        base.OnClosing(e);
    }

    // ---- Window chrome -------------------------------------------------------------------

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    private void ApplyWindowStyle()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = Theme.IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    private void Minimise_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void DismissTip_Click(object sender, RoutedEventArgs e) => _vm.ShowChargeTip = false;

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsPopup.IsOpen = !SettingsPopup.IsOpen;

    private void Buzz_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is PadViewModel vm) _source.Identify(vm.Id);
    }

    private SignalTestWindow? _signalTest;

    private void SignalTest_Click(object sender, RoutedEventArgs e)
    {
        if (_signalTest is { IsVisible: true })
        {
            _signalTest.Activate();
            return;
        }
        _signalTest = new SignalTestWindow(_source, _store) { Owner = this };
        _signalTest.Show();
    }

    private void Body_Click(object sender, RoutedEventArgs e)
    {
        _colourTarget?.SetBody(((FrameworkElement)sender).Tag as string ?? "");
        ColourPopup.IsOpen = false;
        Refresh();
    }

    private void Lights_Click(object sender, RoutedEventArgs e)
    {
        _colourTarget?.SetLights(((FrameworkElement)sender).DataContext is LightsChoice choice ? choice.Count : 0);
        ColourPopup.IsOpen = false;
        Refresh();
    }

    /// <summary>The colour menu's content for the first controller, outside its popup (development preview).</summary>
    internal FrameworkElement TakeColourMenuForPreview()
    {
        Refresh();
        LightsList.ItemsSource = _vm.Pads[0].LightsChoices();
        var content = (FrameworkElement)ColourPopup.Child;
        ColourPopup.Child = null;
        return content;
    }

    // ---- Renaming ------------------------------------------------------------------------

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Keyboard.ClearFocus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget(); // undo typing
            Keyboard.ClearFocus();
        }
    }

    private void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

    private void CommitRenameOnOutsideClick(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox box && !box.IsMouseOver)
            Keyboard.ClearFocus();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Find<TextBox>(ContainerOf(sender), "NameBox") is { } box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    // ---- Card menu -----------------------------------------------------------------------

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (Find<Border>(ContainerOf(sender), "Card")?.ContextMenu is not { } menu) return;
        menu.DataContext = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // ---- Colour --------------------------------------------------------------------------

    private void Badge_Click(object sender, RoutedEventArgs e) => OpenColourPopup(sender as FrameworkElement);

    private void ColourMenu_Click(object sender, RoutedEventArgs e) =>
        OpenColourPopup(Find<Button>(ContainerOf(sender), "Badge"), ((FrameworkElement)sender).DataContext as PadViewModel);

    private void OpenColourPopup(FrameworkElement? anchor, PadViewModel? vm = null)
    {
        _colourTarget = vm ?? anchor?.DataContext as PadViewModel;
        if (_colourTarget is null || anchor is null) return;
        LightsList.ItemsSource = _colourTarget.LightsChoices();
        ColourPopup.PlacementTarget = anchor;
        ColourPopup.IsOpen = true;
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SolidColorBrush brush)
            _colourTarget?.SetColour(brush.Color);
        ColourPopup.IsOpen = false;
        Refresh();
    }

    private void CustomColour_Click(object sender, RoutedEventArgs e)
    {
        ColourPopup.IsOpen = false;
        if (_colourTarget is not { } target) return;
        var current = target.IdentityColor;
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            FullOpen = true,
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            target.SetColour(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
        Refresh();
    }

    // ---- Forget --------------------------------------------------------------------------

    private void Forget_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not PadViewModel vm || vm.IsConnected) return;
        var answer = MessageBox.Show(this,
            $"Forget \"{vm.Name}\"? Its name and colour will be removed. It comes back as a new controller next time it connects.",
            "Padglow", MessageBoxButton.OKCancel, MessageBoxImage.None);
        if (answer != MessageBoxResult.OK) return;
        _source.Forget(vm.Id);
        Refresh();
    }

    // ---- Helpers -------------------------------------------------------------------------

    /// <summary>The card container for the item a menu item / button belongs to.</summary>
    private DependencyObject? ContainerOf(object sender) =>
        ((FrameworkElement)sender).DataContext is PadViewModel vm
            ? PadsList.ItemContainerGenerator.ContainerFromItem(vm)
            : null;

    private static T? Find<T>(DependencyObject? root, string name) where T : FrameworkElement
    {
        if (root is null) return null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match && match.Name == name) return match;
            if (Find<T>(child, name) is { } found) return found;
        }
        return null;
    }
}
