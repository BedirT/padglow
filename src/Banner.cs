using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Padglow;

/// <summary>
/// The README banner (padglow.exe --preview docs/images/banner.png dark banner), composed from the app's own
/// pieces so it always matches: logo, wordmark, real controller rows and the in-game alert pill.
/// </summary>
internal static class Banner
{
    public const double Width = 1280, Height = 420;

    public static Window Build(Application app, DemoSource demo)
    {
        var pads = demo.Snapshot().Select(s => new PadViewModel(s, () => { })).ToList();
        var canvas = new Grid { Width = Width, Height = Height, ClipToBounds = true };

        // Background: deep charcoal with soft glows in the four player colours.
        canvas.Children.Add(new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x10, 0x10, 0x13), Color.FromRgb(0x19, 0x19, 0x1F), 20),
        });
        AddGlow(canvas, Color.FromRgb(0x4C, 0x7D, 0xFF), 980, 40, 420, 0.55);
        AddGlow(canvas, Color.FromRgb(0xFF, 0x5A, 0x5F), 1180, 300, 360, 0.42);
        AddGlow(canvas, Color.FromRgb(0x2B, 0xB6, 0x73), 760, 380, 340, 0.36);
        AddGlow(canvas, Color.FromRgb(0xFF, 0xB0, 0x20), 640, 0, 260, 0.22);

        // Left: logo, name, tagline, chips.
        var left = new StackPanel { Margin = new Thickness(84, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Width = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/padglow;component/assets/app-icon.png")),
            Width = 88, Height = 88, Margin = new Thickness(-6, 0, 16, 0),
        });
        RenderOptions.SetBitmapScalingMode(title.Children[0], BitmapScalingMode.HighQuality);
        title.Children.Add(Text("Padglow", 78, FontWeights.SemiBold, Colors.White, display: true, margin: new Thickness(0, -6, 0, 0)));
        left.Children.Add(title);
        left.Children.Add(Text("Battery, charging and light colours for your PS5 controllers, living quietly in your Windows tray.",
            23, FontWeights.Normal, Color.FromRgb(0xC9, 0xC6, 0xC0), margin: new Thickness(4, 14, 0, 0), wrap: true));
        var chips = new WrapPanel { Margin = new Thickness(4, 24, 0, 0) };
        foreach (var chip in new[] { "Windows 10 & 11", "Free & open source", "Made for couch co-op" })
            chips.Children.Add(new Border
            {
                Margin = new Thickness(0, 0, 10, 0),
                Padding = new Thickness(14, 6, 14, 7),
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = Text(chip, 15, FontWeights.Normal, Color.FromRgb(0xE6, 0xE3, 0xDE)),
            });
        left.Children.Add(chips);
        canvas.Children.Add(left);

        // Right: a slightly tilted panel of real controller rows, plus the in-game alert pill.
        var rows = new ItemsControl
        {
            ItemsSource = pads.Take(3).ToList(),
            ItemTemplate = (DataTemplate)app.Resources["CompactPadRow"],
        };
        var panel = new Border
        {
            Width = 380,
            Padding = new Thickness(14, 14, 14, 8),
            CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(Color.FromRgb(0x17, 0x17, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = rows,
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Direction = 270, Opacity = 0.55 },
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(790, 96, 0, 0),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(-3),
        };
        TextElement(panel);
        canvas.Children.Add(panel);

        var alert = new Border
        {
            Padding = new Thickness(12, 9, 16, 9),
            CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x22, 0x22, 0x27)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.5 },
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(930, 34, 0, 0),
            Child = AlertContent(pads[1]),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(2),
        };
        TextElement(alert);
        canvas.Children.Add(alert);

        return new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            Background = Brushes.Transparent,
            Content = canvas,
            UseLayoutRounding = true,
        };
    }

    private static FrameworkElement AlertContent(PadViewModel pad)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new ContentPresenter
        {
            Content = pad,
            ContentTemplate = (DataTemplate)Application.Current.Resources["PadGlyph"],
            Width = 36, Height = 24, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        words.Children.Add(Text(pad.Name, 14, FontWeights.SemiBold, Colors.White));
        words.Children.Add(Text("below 20% · plug in soon", 12, FontWeights.Normal, Color.FromRgb(0xB8, 0xB5, 0xAF)));
        row.Children.Add(words);
        row.Children.Add(Text("~15%", 21, FontWeights.SemiBold, Color.FromRgb(0xFF, 0x6B, 0x57), display: true));
        return row;
    }

    private static void AddGlow(Grid canvas, Color colour, double x, double y, double radius, double strength)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * strength), colour.R, colour.G, colour.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 1));
        canvas.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = radius * 2, Height = radius * 2, Fill = brush,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(x - radius, y - radius, 0, 0),
        });
    }

    private static TextBlock Text(string text, double size, FontWeight weight, Color colour,
        bool display = false, Thickness margin = default, bool wrap = false) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = new SolidColorBrush(colour),
        FontFamily = (FontFamily)Application.Current.Resources[display ? "DisplayFont" : "UiFont"],
        Margin = margin,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        LineHeight = wrap ? size * 1.4 : double.NaN,
    };

    private static void TextElement(FrameworkElement e)
    {
        System.Windows.Documents.TextElement.SetForeground(e, new SolidColorBrush(Color.FromRgb(0xF2, 0xF0, 0xEC)));
        System.Windows.Documents.TextElement.SetFontFamily(e, (FontFamily)Application.Current.Resources["UiFont"]);
    }
}
