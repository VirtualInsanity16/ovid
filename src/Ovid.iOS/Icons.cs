using CoreGraphics;
using UIKit;

namespace Ovid.iOS;

/// <summary>The same hand-drawn green icons as the Linux app: an open folder, a floppy disk and a blank page.</summary>
internal static class Icons
{
    public static UIImage Save() => Make(DrawFloppy);
    public static UIImage Open() => Make(DrawFolder);
    public static UIImage New() => Make(DrawNewPage);

    private static UIImage Make(Action<CGContext, nfloat> draw, nfloat? size = null)
    {
        nfloat s = size ?? 24;
        var renderer = new UIGraphicsImageRenderer(new CGSize(s, s));
        var image = renderer.CreateImage(ctx =>
        {
            var cg = ctx.CGContext;
            cg.SetLineJoin(CGLineJoin.Round);
            cg.SetLineCap(CGLineCap.Round);
            // Soft glow first, then the crisp line on top.
            cg.SetStrokeColor(Theme.Green.ColorWithAlpha(0.25f).CGColor);
            cg.SetLineWidth(4);
            draw(cg, s);
            cg.StrokePath();
            cg.SetStrokeColor(Theme.Green.CGColor);
            cg.SetLineWidth(1.6f);
            draw(cg, s);
            cg.StrokePath();
        });
        return image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
    }

    private static void DrawFloppy(CGContext cr, nfloat s)
    {
        nfloat m = s * 0.12f, w = s - 2 * m, cut = s * 0.18f;
        cr.MoveTo(m, m);
        cr.AddLineToPoint(m + w - cut, m);
        cr.AddLineToPoint(m + w, m + cut);
        cr.AddLineToPoint(m + w, m + w);
        cr.AddLineToPoint(m, m + w);
        cr.ClosePath();
        cr.AddRect(new CGRect(m + w * 0.22f, m, w * 0.5f, w * 0.3f));      // metal shutter
        cr.AddRect(new CGRect(m + w * 0.16f, m + w * 0.56f, w * 0.68f, w * 0.44f)); // label
    }

    private static void DrawNewPage(CGContext cr, nfloat s)
    {
        nfloat left = s * 0.2f, right = s * 0.8f, top = s * 0.1f, bottom = s * 0.9f, fold = s * 0.2f;
        cr.MoveTo(left, top);
        cr.AddLineToPoint(right - fold, top);
        cr.AddLineToPoint(right, top + fold);
        cr.AddLineToPoint(right, bottom);
        cr.AddLineToPoint(left, bottom);
        cr.ClosePath();
        cr.MoveTo(right - fold, top);
        cr.AddLineToPoint(right - fold, top + fold);
        cr.AddLineToPoint(right, top + fold);
        nfloat cx = s * 0.5f, cy = s * 0.6f, arm = s * 0.15f;
        cr.MoveTo(cx - arm, cy);
        cr.AddLineToPoint(cx + arm, cy);
        cr.MoveTo(cx, cy - arm);
        cr.AddLineToPoint(cx, cy + arm);
    }

    private static void DrawFolder(CGContext cr, nfloat s)
    {
        nfloat m = s * 0.1f, w = s - 2 * m, top = m + w * 0.18f;
        cr.MoveTo(m, top);
        cr.AddLineToPoint(m, m + w * 0.88f);
        cr.AddLineToPoint(m + w, m + w * 0.88f);
        cr.AddLineToPoint(m + w, top + w * 0.12f);
        cr.AddLineToPoint(m + w * 0.45f, top + w * 0.12f);
        cr.AddLineToPoint(m + w * 0.36f, top);
        cr.ClosePath();
        cr.MoveTo(m, m + w * 0.88f);                    // open flap
        cr.AddLineToPoint(m + w * 0.16f, top + w * 0.3f);
        cr.AddLineToPoint(m + w, top + w * 0.3f);
    }
}
