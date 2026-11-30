using System.Drawing.Drawing2D;

namespace SimTraceHub.Agent;

/// <summary>
/// Tray icons drawn at runtime: the "ST" mark (same geometry as tools/make_icon.py and the web logo) on a filled tile,
/// red while the agent is not connected to the platform and green once it is.
/// </summary>
internal static class Icons
{
    public static readonly Color Connected = Color.FromArgb(0x20, 0xE3, 0x9B);
    public static readonly Color Disconnected = Color.FromArgb(0xE5, 0x48, 0x4D);

    public static Icon Create(Color tile)
    {
        const int size = 32;
        // White mark on both tiles (red and green).
        var mark = Color.White;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            // The art is drawn in a 920-unit square starting at (155, 160).
            const float scale = size / 920f;
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-155, -160);

            using (var square = RoundedSquare(155, 160, 920, 190))
            using (var bg = new SolidBrush(tile))
                g.FillPath(bg, square);

            using var pen = new Pen(mark, 74) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            using (var loop = new GraphicsPath())
            {
                loop.AddLine(300, 772, 700, 772);
                loop.AddBezier(700, 772, 740, 772, 760, 755, 768, 725);
                loop.AddLine(768, 725, 812, 560);
                loop.AddBezier(812, 560, 818, 540, 832, 530, 855, 530);
                loop.AddLine(855, 530, 925, 530);
                loop.AddArc(875, 430, 100, 100, 90, -180);
                loop.AddLine(925, 430, 430, 430);
                loop.AddBezier(430, 430, 375, 430, 345, 470, 345, 510);
                loop.AddBezier(345, 510, 345, 560, 380, 600, 430, 600);
                loop.AddLine(430, 600, 535, 600);
                loop.AddBezier(535, 600, 560, 600, 572, 625, 572, 650);
                loop.AddBezier(572, 650, 572, 680, 555, 700, 530, 700);
                loop.AddLine(530, 700, 300, 700);
                loop.AddArc(264, 700, 72, 72, 270, -180);
                loop.CloseFigure();
                g.DrawPath(pen, loop);
            }
            g.DrawLines(pen, [new PointF(450, 520), new PointF(715, 520), new PointF(655, 700)]);
        }
        var handle = bmp.GetHicon();
        using var temp = Icon.FromHandle(handle);
        var icon = (Icon)temp.Clone();
        DestroyIcon(handle);
        return icon;
    }

    private static GraphicsPath RoundedSquare(float x, float y, float size, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + size - d, y, d, d, 270, 90);
        path.AddArc(x + size - d, y + size - d, d, d, 0, 90);
        path.AddArc(x, y + size - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
