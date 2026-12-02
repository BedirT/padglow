using System.Drawing;
using System.Windows.Forms;

namespace Padglow;

/// <summary>
/// A single tray icon for all controllers: the padglow logo with a small status dot
/// (red = a controller is low, amber = one is charging). Click for the flyout, double-click for the window.
/// </summary>
internal sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private string? _key;
    private IntPtr _handle;

    public event Action? FlyoutRequested;
    public event Action? OpenRequested;
    public event Action? ExitRequested;

    public TrayManager()
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Open Padglow", null, (_, _) => OpenRequested?.Invoke());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Exit", null, (_, _) => ExitRequested?.Invoke());

        _icon = new NotifyIcon { ContextMenuStrip = _menu, Text = "Padglow" };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) FlyoutRequested?.Invoke();
        };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
        };
        // Shown (or kept hidden) by the first Update() call from the host.
    }

    /// <param name="hideWhenIdle">Hide the icon entirely while no controller is on.</param>
    public void Update(IReadOnlyList<PadState> pads, bool hideWhenIdle = false)
    {
        int size = SystemInformation.SmallIconSize.Width;
        var on = pads.Where(p => p.Connected).OrderBy(p => p.Record.Slot).ToList();

        bool visible = !(hideWhenIdle && on.Count == 0);
        if (_icon.Visible != visible) _icon.Visible = visible;
        if (!visible) return;
        bool low = on.Any(p => p.Charge == ChargeState.Discharging && p.Level is >= 0 and <= 1);
        bool charging = on.Any(p => p.Charge == ChargeState.Charging);

        string tooltip = on.Count == 0
            ? "padglow · no controllers on"
            : "padglow · " + string.Join(" · ", on.Select(Describe));
        if (tooltip.Length > 127) tooltip = tooltip[..126] + "…";

        string key = $"{size}|{on.Count > 0}|{low}|{charging}|{tooltip}";
        if (key == _key) return;
        _key = key;

        IntPtr handle = IconRenderer.RenderTrayIcon(size, on.Count > 0, low, charging);
        var oldIcon = _icon.Icon;
        var oldHandle = _handle;
        _icon.Icon = Icon.FromHandle(handle);
        _handle = handle;
        oldIcon?.Dispose();
        if (oldHandle != IntPtr.Zero) IconRenderer.DestroyIcon(oldHandle);
        _icon.Text = tooltip;
    }

    private static string Describe(PadState pad)
    {
        string pct = pad.Level < 0 ? "?" : pad.Level >= 10 ? "100%" : $"~{pad.Level * 10 + 5}%";
        string extra = pad.Charge == ChargeState.Charging ? " ⚡" : "";
        return $"{pad.Record.Name} {pct}{extra}";
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_handle != IntPtr.Zero) IconRenderer.DestroyIcon(_handle);
        _menu.Dispose();
    }
}
