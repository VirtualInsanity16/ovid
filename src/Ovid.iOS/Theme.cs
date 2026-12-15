using Foundation;
using Ovid.Core;
using UIKit;

namespace Ovid.iOS;

/// <summary>The green-phosphor colours and the three fonts, matching the Linux app.</summary>
internal static class Theme
{
    public static readonly UIColor Green = UIColor.FromRGB(0x33, 0xff, 0x66);
    public static readonly UIColor DimGreen = UIColor.FromRGB(0x1c, 0x94, 0x40);
    public static readonly UIColor DarkGreen = UIColor.FromRGB(0x0f, 0x5a, 0x26);
    public static readonly UIColor Border = UIColor.FromRGB(0x0c, 0x33, 0x17);
    public static readonly UIColor Background = UIColor.FromRGB(0x03, 0x07, 0x03);
    public static readonly UIColor Selection = UIColor.FromRGB(0x14, 0x5a, 0x28);

    /// <summary>The cursor: green, a little see-through so the letter under the block still shows.</summary>
    public static readonly UIColor Cursor = UIColor.FromRGBA(0x33, 0xff, 0x66, 0x9c);

    public static bool IsPad => UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad;

    /// <summary>The soft glow around every letter.</summary>
    public static NSShadow Glow() => new()
    {
        ShadowColor = UIColor.FromRGBA(0x33, 0xff, 0x66, 0xb0),
        ShadowBlurRadius = 6,
        ShadowOffset = CoreGraphics.CGSize.Empty,
    };

    /// <summary>Point size on screen. VT323 is drawn small for its size, so it gets a bigger one.</summary>
    public static nfloat PointSize(FontChoice f) => f == FontChoice.Terminal ? (IsPad ? 30 : 25) : (IsPad ? 21 : 18);

    // PostScript names: regular, bold, italic, bold italic. Times New Roman ships with iOS;
    // Courier Prime and VT323 are bundled (see UIAppFonts in Info.plist).
    private static string[] Faces(FontChoice f) => f switch
    {
        FontChoice.TimesNewRoman => new[] { "TimesNewRomanPSMT", "TimesNewRomanPS-BoldMT", "TimesNewRomanPS-ItalicMT", "TimesNewRomanPS-BoldItalicMT" },
        FontChoice.Typewriter => new[] { "CourierPrime-Regular", "CourierPrime-Bold", "CourierPrime-Italic", "CourierPrime-BoldItalic" },
        _ => new[] { "VT323-Regular", "", "", "" },
    };

    /// <summary>
    /// The font for a style. VT323 has no bold or italic face, so for it <paramref name="fakeBold"/> and
    /// <paramref name="fakeItalic"/> come back true and the text is thickened and slanted instead.
    /// </summary>
    public static UIFont Font(FontChoice f, bool bold, bool italic, out bool fakeBold, out bool fakeItalic, nfloat? size = null)
    {
        var faces = Faces(f);
        var points = size ?? PointSize(f);
        var name = faces[(bold ? 1 : 0) + (italic ? 2 : 0)];
        var font = name.Length > 0 ? UIFont.FromName(name, points) : null;
        if (font != null)
        {
            fakeBold = fakeItalic = false;
            return font;
        }
        fakeBold = bold;
        fakeItalic = italic;
        return UIFont.FromName(faces[0], points)
               ?? (f == FontChoice.TimesNewRoman ? UIFont.SystemFontOfSize(points) : UIFont.GetMonospacedSystemFont(points, UIFontWeight.Regular))!;
    }

    public static UIFont Font(FontChoice f, nfloat size) => Font(f, false, false, out _, out _, size);

    /// <summary>True when the font file for this choice was found (used by the self-test).</summary>
    public static bool HasFont(FontChoice f) => UIFont.FromName(Faces(f)[0], 12) != null;
}
