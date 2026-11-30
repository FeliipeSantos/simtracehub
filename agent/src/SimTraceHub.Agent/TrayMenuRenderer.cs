using System.Drawing.Drawing2D;

namespace SimTraceHub.Agent;

/// <summary>
/// Tray menu renderer: a checked item shows only a small, thin check mark (no highlighted box behind it).
/// </summary>
internal sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
{
    private static readonly Color CheckColor = Color.FromArgb(0x55, 0x55, 0x5A);

    public TrayMenuRenderer() => RoundedEdges = false;

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        // About 55% of the image slot, centred.
        var size = r.Height * 0.55f;
        var x = r.Left + (r.Width - size) / 2f;
        var y = r.Top + (r.Height - size) / 2f;

        var g = e.Graphics;
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(CheckColor, Math.Max(1.2f, r.Height / 12f))
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round,
        };
        g.DrawLines(pen,
        [
            new PointF(x, y + size * 0.55f),
            new PointF(x + size * 0.36f, y + size * 0.88f),
            new PointF(x + size, y + size * 0.15f),
        ]);
        g.SmoothingMode = smoothing;
    }
}
