using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Padglow;

/// <summary>Draws the per-controller tray icons: identity-colour frame, battery number coloured by charge state.</summary>
internal static class IconRenderer
{
    public static readonly Color ChargingColor = Color.FromArgb(0xFF, 0xD2, 0x3F);
    public static readonly Color FullColor = Color.FromArgb(0x4C, 0xD9, 0x64);
    public static readonly Color LowColor = Color.FromArgb(0xFF, 0x5A, 0x5A);

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr handle);

    public static Color TextColor(int battery, ChargeState charge) => charge switch
    {
        ChargeState.Charging => ChargingColor,
        ChargeState.Full => FullColor,
        _ when battery >= 0 && battery <= 20 => LowColor,
        _ => Color.White,
    };

    /// <summary>Returns an HICON the caller must free with <see cref="DestroyIcon"/>.</summary>
    public static IntPtr RenderPadIcon(int size, Color identity, int battery, ChargeState charge)
    {
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float frame = Math.Max(2f, size / 7f);
            var outer = new RectangleF(0, 0, size, size);
            using (var path = RoundedRect(outer, size / 4.5f))
            using (var brush = new SolidBrush(identity))
                g.FillPath(brush, path);

            var inner = RectangleF.Inflate(outer, -frame, -frame);
            using (var path = RoundedRect(inner, size / 7f))
            using (var brush = new SolidBrush(Color.FromArgb(0x1A, 0x1A, 0x1E)))
                g.FillPath(brush, path);

            string text = battery < 0 ? "?" : battery.ToString();
            DrawFitted(g, text, inner, TextColor(battery, charge));
        }
        return bitmap.GetHicon();
    }

    /// <summary>
    /// The single tray icon: the app logo (faded when nothing is on), with a small status dot:
    /// red when a controller is low, green while one is charging. Caller frees with <see cref="DestroyIcon"/>.
    /// </summary>
    public static IntPtr RenderTrayIcon(int size, bool anyOn, bool low, bool charging)
    {
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using (var logo = AppBitmap(size))
            {
                if (anyOn)
                {
                    g.DrawImage(logo, 0, 0, size, size);
                }
                else
                {
                    var faded = new ColorMatrix { Matrix33 = 0.45f };
                    using var attributes = new ImageAttributes();
                    attributes.SetColorMatrix(faded);
                    g.DrawImage(logo, new Rectangle(0, 0, size, size), 0, 0, size, size, GraphicsUnit.Pixel, attributes);
                }
            }

            Color? dot = low ? Color.FromArgb(0xE5, 0x48, 0x4D) : charging ? Color.FromArgb(0x2E, 0x9B, 0x55) : null;
            if (dot is { } colour)
            {
                float d = Math.Max(6f, size * 0.42f);
                var rect = new RectangleF(size - d, size - d, d - 0.5f, d - 0.5f);
                using var ring = new SolidBrush(Color.White);
                g.FillEllipse(ring, RectangleF.Inflate(rect, 0.5f, 0.5f));
                using var fill = new SolidBrush(colour);
                g.FillEllipse(fill, RectangleF.Inflate(rect, -Math.Max(1f, size / 16f), -Math.Max(1f, size / 16f)));
            }
        }
        return bitmap.GetHicon();
    }

    /// <summary>Neutral icon used for the window and when no controller is connected.</summary>
    public static Icon AppIcon(int size = 32)
    {
        using var bitmap = AppBitmap(size);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// <summary>Writes a multi-size .ico (PNG entries) of the app icon, used as the exe icon.</summary>
    public static void WriteAppIco(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = sizes.Select(s =>
        {
            using var bmp = AppBitmap(s);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }).ToList();

        using var file = File.Create(path);
        using var w = new BinaryWriter(file);
        w.Write((ushort)0);            // reserved
        w.Write((ushort)1);            // type: icon
        w.Write((ushort)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0);          // palette
            w.Write((byte)0);          // reserved
            w.Write((ushort)1);        // planes
            w.Write((ushort)32);       // bits per pixel
            w.Write(images[i].Length);
            w.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) w.Write(image);
    }

    private static Bitmap? _artwork;

    /// <summary>The app icon artwork (assets/app-icon.png, embedded), or null if missing.</summary>
    private static Bitmap? Artwork
    {
        get
        {
            if (_artwork is not null) return _artwork;
            using var stream = typeof(IconRenderer).Assembly.GetManifestResourceStream("padglow.app-icon.png");
            if (stream is null) return null;
            using var loaded = new Bitmap(stream);
            _artwork = new Bitmap(loaded); // detach from the stream
            return _artwork;
        }
    }

    private static Bitmap AppBitmap(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        if (Artwork is { } art)
        {
            using var g = Graphics.FromImage(bitmap);
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            // Small sizes: use the full square so the controller stays legible.
            float pad = size <= 24 ? 0 : size * 0.02f;
            g.DrawImage(art, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad));
            return bitmap;
        }

        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float s = size;
            using var body = new SolidBrush(Color.FromArgb(0x3B, 0x82, 0xF6));
            using var path = new GraphicsPath();
            // Simple gamepad silhouette: body plus two grips.
            path.AddPath(RoundedRect(new RectangleF(s * 0.06f, s * 0.28f, s * 0.88f, s * 0.40f), s * 0.18f), false);
            path.AddEllipse(s * 0.04f, s * 0.42f, s * 0.36f, s * 0.42f);
            path.AddEllipse(s * 0.60f, s * 0.42f, s * 0.36f, s * 0.42f);
            path.FillMode = FillMode.Winding;
            g.FillPath(body, path);
            using var white = new SolidBrush(Color.White);
            g.FillEllipse(white, s * 0.22f, s * 0.38f, s * 0.14f, s * 0.14f);
            g.FillEllipse(white, s * 0.64f, s * 0.38f, s * 0.14f, s * 0.14f);
        }
        return bitmap;
    }

    private static void DrawFitted(Graphics g, string text, RectangleF box, Color color)
    {
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
        };
        float em = box.Height * 0.95f;
        Font font;
        while (true)
        {
            font = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
            var measured = g.MeasureString(text, font, PointF.Empty, format);
            if ((measured.Width <= box.Width * 1.02f && measured.Height <= box.Height * 1.25f) || em < 5) break;
            font.Dispose();
            em -= 0.5f;
        }
        using (font)
        using (var brush = new SolidBrush(color))
        {
            var centre = new RectangleF(box.X, box.Y + box.Height * 0.03f, box.Width, box.Height);
            g.DrawString(text, font, brush, centre, format);
        }
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
