using Cairo;
using Gtk;

namespace Ovid;

/// <summary>Small hand-drawn green icons, so the look does not depend on the system icon theme.</summary>
internal static class Icons
{
    public static Widget Save() => Make(DrawFloppy);
    public static Widget Open() => Make(DrawFolder);
    public static Widget New() => Make(DrawNewPage);

    private static Widget Make(Action<Context, double> draw)
    {
        var area = new DrawingArea();
        area.SetSizeRequest(22, 22);
        area.Drawn += (_, args) =>
        {
            var cr = args.Cr;
            double s = Math.Min(area.AllocatedWidth, area.AllocatedHeight);
            cr.LineWidth = 1.6;
            cr.LineJoin = LineJoin.Round;
            // Soft glow first, then the crisp line on top.
            cr.SetSourceRGBA(Theme.R, Theme.G, Theme.B, 0.25);
            cr.LineWidth = 4;
            draw(cr, s);
            cr.Stroke();
            cr.SetSourceRGB(Theme.R, Theme.G, Theme.B);
            cr.LineWidth = 1.6;
            draw(cr, s);
            cr.Stroke();
        };
        return area;
    }

    private static void DrawFloppy(Context cr, double s)
    {
        double m = s * 0.12, w = s - 2 * m, cut = s * 0.18;
        cr.MoveTo(m, m);
        cr.LineTo(m + w - cut, m);
        cr.LineTo(m + w, m + cut);
        cr.LineTo(m + w, m + w);
        cr.LineTo(m, m + w);
        cr.ClosePath();
        // Metal shutter
        cr.Rectangle(m + w * 0.22, m, w * 0.5, w * 0.3);
        // Label
        cr.Rectangle(m + w * 0.16, m + w * 0.56, w * 0.68, w * 0.44);
    }

    private static void DrawNewPage(Context cr, double s)
    {
        // A blank sheet with a folded corner and a small plus sign.
        double left = s * 0.2, right = s * 0.8, top = s * 0.1, bottom = s * 0.9, fold = s * 0.2;
        cr.MoveTo(left, top);
        cr.LineTo(right - fold, top);
        cr.LineTo(right, top + fold);
        cr.LineTo(right, bottom);
        cr.LineTo(left, bottom);
        cr.ClosePath();
        cr.MoveTo(right - fold, top);
        cr.LineTo(right - fold, top + fold);
        cr.LineTo(right, top + fold);
        double cx = s * 0.5, cy = s * 0.6, arm = s * 0.15;
        cr.MoveTo(cx - arm, cy);
        cr.LineTo(cx + arm, cy);
        cr.MoveTo(cx, cy - arm);
        cr.LineTo(cx, cy + arm);
    }

    private static void DrawFolder(Context cr, double s)
    {
        double m = s * 0.1, w = s - 2 * m, top = m + w * 0.18;
        cr.MoveTo(m, top);
        cr.LineTo(m, m + w * 0.88);
        cr.LineTo(m + w, m + w * 0.88);
        cr.LineTo(m + w, top + w * 0.12);
        cr.LineTo(m + w * 0.45, top + w * 0.12);
        cr.LineTo(m + w * 0.36, top);
        cr.ClosePath();
        // Open flap
        cr.MoveTo(m, m + w * 0.88);
        cr.LineTo(m + w * 0.16, top + w * 0.3);
        cr.LineTo(m + w * 1.0, top + w * 0.3);
    }
}
