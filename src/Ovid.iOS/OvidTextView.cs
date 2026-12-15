using CoreGraphics;
using Foundation;
using Ovid.Core;
using UIKit;

namespace Ovid.iOS;

/// <summary>
/// The writing surface. iOS draws and blinks the cursor itself; Ovid widens it into an old-terminal
/// block, tinted slightly see-through so the letter under it still shows.
/// </summary>
internal sealed class OvidTextView : UITextView
{
    private readonly Dictionary<FontChoice, nfloat> _blockWidths = new();

    public FontChoice FontChoice { get; set; } = FontChoice.Typewriter;

    public OvidTextView()
    {
        BackgroundColor = Theme.Background;
        TintColor = Theme.Cursor;
        KeyboardAppearance = UIKeyboardAppearance.Dark;
        AllowsEditingTextAttributes = false;   // B/I/U come only from Ovid's own buttons
        AlwaysBounceVertical = true;
        KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive;
        TextContainerInset = new UIEdgeInsets(18, 0, 120, 0);
        AutocapitalizationType = UITextAutocapitalizationType.Sentences;
        IndicatorStyle = UIScrollViewIndicatorStyle.White;
    }

    public override CGRect GetCaretRectForPosition(UITextPosition? position)
    {
        var r = base.GetCaretRectForPosition(position);
        if (r.IsEmpty || double.IsInfinity(r.X)) return r;
        r.Width = BlockWidth();
        return r;
    }

    private nfloat BlockWidth()
    {
        if (!_blockWidths.TryGetValue(FontChoice, out var w))
        {
            var font = Theme.Font(FontChoice, Theme.PointSize(FontChoice));
            w = new NSString("M").GetSizeUsingAttributes(new UIStringAttributes { Font = font }).Width;
            w = (nfloat)Math.Max(6, Math.Round(w * 0.92));
            _blockWidths[FontChoice] = w;
        }
        return w;
    }
}

/// <summary>Faint horizontal CRT scanlines laid over the whole screen. Touches pass straight through.</summary>
internal sealed class ScanlineView : UIView
{
    public ScanlineView()
    {
        UserInteractionEnabled = false;
        Opaque = false;
        var pattern = new UIGraphicsImageRenderer(new CGSize(4, 3)).CreateImage(ctx =>
        {
            ctx.CGContext.SetFillColor(UIColor.FromRGBA(0, 0, 0, 0x30).CGColor);
            ctx.CGContext.FillRect(new CGRect(0, 2, 4, 1));
        });
        BackgroundColor = UIColor.FromPatternImage(pattern);
        IsAccessibilityElement = false;
    }
}
