using Foundation;
using Ovid.Core;
using UIKit;

namespace Ovid.iOS;

/// <summary>Bold, italic and underline for one stretch of text.</summary>
internal readonly record struct Style(bool Bold, bool Italic, bool Underline)
{
    public bool Get(StyleKind k) => k switch { StyleKind.Bold => Bold, StyleKind.Italic => Italic, _ => Underline };

    public Style With(StyleKind k, bool on) => k switch
    {
        StyleKind.Bold => this with { Bold = on },
        StyleKind.Italic => this with { Italic = on },
        _ => this with { Underline = on },
    };
}

internal enum StyleKind { Bold, Italic, Underline }

/// <summary>
/// Converts between Ovid's document model (shared with the Linux app) and the attributed text UIKit shows.
/// Each stretch of text carries Ovid's own bold/italic/underline markers next to the visual attributes,
/// so reading the style back never depends on guessing from fonts.
/// </summary>
internal static class RichText
{
    private static readonly NSString BoldKey = new("OvidBold");
    private static readonly NSString ItalicKey = new("OvidItalic");
    private static readonly NSString UnderlineKey = new("OvidUnderline");

    public static NSDictionary<NSString, NSObject> Attributes(FontChoice fontChoice, Style style)
    {
        var font = Theme.Font(fontChoice, style.Bold, style.Italic, out bool fakeBold, out bool fakeItalic);
        var paragraph = new NSMutableParagraphStyle
        {
            LineSpacing = font.PointSize * 0.3f,
            ParagraphSpacing = font.PointSize * 0.35f,
            LineBreakMode = UILineBreakMode.WordWrap,
        };
        var d = new List<(NSString Key, NSObject Value)>
        {
            (UIStringAttributeKey.Font, font),
            (UIStringAttributeKey.ForegroundColor, Theme.Green),
            (UIStringAttributeKey.Shadow, Theme.Glow()),
            (UIStringAttributeKey.ParagraphStyle, paragraph),
            (BoldKey, NSNumber.FromBoolean(style.Bold)),
            (ItalicKey, NSNumber.FromBoolean(style.Italic)),
            (UnderlineKey, NSNumber.FromBoolean(style.Underline)),
        };
        if (style.Underline)
        {
            d.Add((UIStringAttributeKey.UnderlineStyle, NSNumber.FromInt32((int)NSUnderlineStyle.Single)));
            d.Add((UIStringAttributeKey.UnderlineColor, Theme.Green));
        }
        // Negative stroke width draws the outline and fills it, which thickens the letters.
        if (fakeBold) d.Add((UIStringAttributeKey.StrokeWidth, NSNumber.FromFloat(-4f)));
        if (fakeItalic) d.Add((UIStringAttributeKey.Obliqueness, NSNumber.FromFloat(0.2f)));
        return new NSDictionary<NSString, NSObject>(d.Select(p => p.Key).ToArray(), d.Select(p => p.Value).ToArray());
    }

    public static Style StyleOf(NSDictionary? attributes) => attributes == null
        ? default
        : new Style(Flag(attributes, BoldKey), Flag(attributes, ItalicKey), Flag(attributes, UnderlineKey));

    private static bool Flag(NSDictionary d, NSString key) => d[key] is NSNumber n && n.BoolValue;

    public static NSAttributedString ToAttributed(OvidDocument doc)
    {
        var s = new NSMutableAttributedString();
        foreach (var run in doc.Runs)
            s.Append(new NSAttributedString(run.Text, Attributes(doc.Font, new Style(run.Bold, run.Italic, run.Underline))));
        return s;
    }

    public static OvidDocument FromAttributed(NSAttributedString text, FontChoice font)
    {
        var doc = new OvidDocument { Font = font };
        if (text.Length == 0) return doc;
        string all = text.Value ?? "";
        text.EnumerateAttributes(new NSRange(0, text.Length), NSAttributedStringEnumeration.None,
            (NSDictionary attrs, NSRange range, ref bool stop) =>
            {
                var st = StyleOf(attrs);
                doc.Append(all.Substring((int)range.Location, (int)range.Length), st.Bold, st.Italic, st.Underline);
            });
        return doc;
    }

    /// <summary>The same text with every stretch redrawn in another font, keeping bold/italic/underline.</summary>
    public static NSAttributedString Restyle(NSAttributedString text, FontChoice font)
        => ToAttributed(FromAttributed(text, font));

    /// <summary>Stretches of <paramref name="range"/> and the style of each.</summary>
    public static List<(NSRange Range, Style Style)> StylesIn(NSAttributedString text, NSRange range)
    {
        var list = new List<(NSRange, Style)>();
        text.EnumerateAttributes(range, NSAttributedStringEnumeration.None,
            (NSDictionary attrs, NSRange r, ref bool stop) => list.Add((r, StyleOf(attrs))));
        return list;
    }

    public static int WordCount(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
