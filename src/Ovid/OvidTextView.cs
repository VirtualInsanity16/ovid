using Cairo;
using Gtk;

namespace Ovid;

/// <summary>
/// A TextView that draws an old-terminal blinking block cursor and faint CRT scanlines.
/// GTK's own thin caret is hidden with CSS (caret-color: transparent).
/// </summary>
internal sealed class OvidTextView : TextView
{
    private const uint BlinkMs = 530;
    private bool _cursorOn = true;
    private uint _blinkTimer;

    public OvidTextView(TextBuffer buffer) : base(buffer)
    {
        WrapMode = WrapMode.WordChar;
        PixelsBelowLines = 6;
        PixelsInsideWrap = 3;
        TopMargin = 48;
        BottomMargin = 160;
        LeftMargin = RightMargin = 60;
        AcceptsTab = true;

        _blinkTimer = GLib.Timeout.Add(BlinkMs, () =>
        {
            _cursorOn = !_cursorOn;
            QueueDraw();
            return true;
        });
        Buffer.Changed += (_, _) => WakeCursor();
        Buffer.MarkSet += (_, a) => { if (a.Mark == Buffer.InsertMark) WakeCursor(); };
        Destroyed += (_, _) => { if (_blinkTimer != 0) GLib.Source.Remove(_blinkTimer); _blinkTimer = 0; };
    }

    /// <summary>Shows the cursor solid right after typing or moving, then resumes blinking.</summary>
    public void WakeCursor()
    {
        _cursorOn = true;
        if (_blinkTimer != 0) GLib.Source.Remove(_blinkTimer);
        _blinkTimer = GLib.Timeout.Add(BlinkMs, () =>
        {
            _cursorOn = !_cursorOn;
            QueueDraw();
            return true;
        });
        QueueDraw();
    }

    /// <summary>Keeps the text in a comfortable column in the middle of the screen.</summary>
    protected override void OnSizeAllocated(Gdk.Rectangle allocation)
    {
        int column = Math.Min(980, Math.Max(300, allocation.Width - 80));
        int side = Math.Max(30, (allocation.Width - column) / 2);
        if (LeftMargin != side) LeftMargin = side;
        if (RightMargin != side) RightMargin = side;
        base.OnSizeAllocated(allocation);
    }

    protected override bool OnDrawn(Context cr)
    {
        // GTK calls draw once per internal window; the effects only belong on the text area.
        var textWindow = GetWindow(TextWindowType.Text);
        if (textWindow == null || !CairoHelper.ShouldDrawWindow(cr, textWindow))
            return base.OnDrawn(cr);

        var watch = DebugTiming ? System.Diagnostics.Stopwatch.StartNew() : null;

        // Render the text into a group, paint it, then add a blurred copy on top for the phosphor glow.
        cr.PushGroup(Content.Color);
        bool result = base.OnDrawn(cr);
        using var text = cr.PopGroup();
        cr.SetSource(text);
        cr.Paint();
        AddGlow(cr, text, scale: 0.5, strength: 0.55);
        AddGlow(cr, text, scale: 0.2, strength: 0.45);

        DrawScanlines(cr);
        if (_cursorOn && HasFocus) DrawBlockCursor(cr);

        if (watch != null) Console.Error.WriteLine($"ovid: draw {AllocatedWidth}x{AllocatedHeight} in {watch.Elapsed.TotalMilliseconds:F1} ms");
        return result;
    }

    private static readonly bool DebugTiming = Environment.GetEnvironmentVariable("OVID_DEBUG_DRAW") == "1";

    /// <summary>
    /// Cheap blur: shrink the rendered text, then stretch it back with smoothing and add it on top.
    /// Black adds nothing, so only the letters bloom.
    /// </summary>
    private static void AddGlow(Context cr, Pattern text, double scale, double strength)
    {
        var clip = cr.ClipExtents();
        double x1 = clip.X, y1 = clip.Y, x2 = clip.X + clip.Width, y2 = clip.Y + clip.Height;
        int w = Math.Max(1, (int)Math.Ceiling((x2 - x1) * scale));
        int h = Math.Max(1, (int)Math.Ceiling((y2 - y1) * scale));
        using var small = new ImageSurface(Format.Rgb24, w, h);
        using (var sc = new Context(small))
        {
            sc.Scale(scale, scale);
            sc.Translate(-x1, -y1);
            sc.SetSource(text);
            sc.Paint();
        }
        cr.Save();
        cr.Operator = Operator.Add;
        cr.Translate(x1, y1);
        cr.Scale(1 / scale, 1 / scale);
        using var blurred = new SurfacePattern(small) { Filter = Filter.Bilinear };
        cr.SetSource(blurred);
        cr.PaintWithAlpha(strength);
        cr.Restore();
    }

    private void DrawScanlines(Context cr)
    {
        cr.Save();
        cr.SetSourceRGBA(0, 0, 0, 0.16);
        int w = AllocatedWidth, h = AllocatedHeight;
        for (int y = 0; y < h; y += 3) cr.Rectangle(0, y, w, 1);
        cr.Fill();
        cr.Restore();
    }

    private void DrawBlockCursor(Context cr)
    {
        var iter = Buffer.GetIterAtMark(Buffer.InsertMark);
        var rect = GetIterLocation(iter);
        int width = rect.Width;
        if (width < 4 || iter.EndsLine() || iter.Char == "\t")
            width = ApproxCharWidth();
        BufferToWindowCoords(TextWindowType.Widget, rect.X, rect.Y, out int x, out int y);

        cr.Save();
        // Faint halo, then a solid block that inverts the letter underneath (green on black becomes black on green).
        cr.SetSourceRGBA(Theme.R, Theme.G, Theme.B, 0.18);
        cr.Rectangle(x - 2, y - 1, width + 4, rect.Height + 2);
        cr.Fill();
        cr.Operator = (Operator)23; // CAIRO_OPERATOR_DIFFERENCE (not in the GTK# enum)
        cr.SetSourceRGB(Theme.R, Theme.G, Theme.B);
        cr.Rectangle(x, y, width, rect.Height);
        cr.Fill();
        cr.Restore();
    }

    private int ApproxCharWidth()
    {
        using var metrics = PangoContext.GetMetrics(PangoContext.FontDescription, null);
        return Math.Max(6, (int)(metrics.ApproximateCharWidth / Pango.Scale.PangoScale));
    }
}
