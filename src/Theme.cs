using System.Windows;
using Microsoft.Win32;

namespace Padglow;

/// <summary>Loads the light or dark palette to match Windows, and swaps it live when the user changes theme.</summary>
internal static class Theme
{
    private const string ColoursPath = "/padglow;component/src/Themes/{0}.xaml";
    private const string StylesPath = "/padglow;component/src/Themes/Styles.xaml";
    private const string CompactPath = "/padglow;component/src/Themes/Compact.xaml";

    public static bool IsDark { get; private set; }

    public static event Action? Changed;

    /// <param name="forceDark">Fixed theme (previews); null follows Windows and tracks changes.</param>
    public static void Initialize(Application app, bool? forceDark = null)
    {
        IsDark = forceDark ?? SystemPrefersDark();
        app.Resources.MergedDictionaries.Add(LoadColours(IsDark)); // index 0: palette
        app.Resources.MergedDictionaries.Add(Load(StylesPath));    // index 1: styles
        app.Resources.MergedDictionaries.Add(Load(CompactPath));   // index 2: flyout / pop-up pieces
        if (forceDark is not null) return;

        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
                app.Dispatcher.BeginInvoke(new Action(() => Refresh(app)));
        };
    }

    private static void Refresh(Application app)
    {
        bool dark = SystemPrefersDark();
        if (dark == IsDark) return;
        IsDark = dark;
        app.Resources.MergedDictionaries[0] = LoadColours(dark);
        Changed?.Invoke();
    }

    private static ResourceDictionary LoadColours(bool dark) =>
        Load(string.Format(ColoursPath, dark ? "Dark" : "Light"));

    private static ResourceDictionary Load(string path) =>
        new() { Source = new Uri(path, UriKind.Relative) };

    private static bool SystemPrefersDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }
}
