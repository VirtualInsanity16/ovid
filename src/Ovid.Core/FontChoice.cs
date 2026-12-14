namespace Ovid.Core;

/// <summary>The three typefaces Ovid offers. The font applies to the whole document.</summary>
public enum FontChoice
{
    TimesNewRoman,
    Typewriter,
    Terminal,
}

public static class FontChoices
{
    public static readonly FontChoice[] All = { FontChoice.TimesNewRoman, FontChoice.Typewriter, FontChoice.Terminal };

    /// <summary>Short label shown on the toolbar.</summary>
    public static string Label(FontChoice f) => f switch
    {
        FontChoice.TimesNewRoman => "Times",
        FontChoice.Typewriter => "Typewriter",
        FontChoice.Terminal => "Terminal",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>Name written into the RTF font table, so Word and LibreOffice pick a sensible font.</summary>
    public static string RtfName(FontChoice f) => f switch
    {
        FontChoice.TimesNewRoman => "Times New Roman",
        FontChoice.Typewriter => "Courier Prime",
        FontChoice.Terminal => "VT323",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>RTF font family keyword (\froman, \fmodern) for the font table.</summary>
    public static string RtfFamily(FontChoice f) => f == FontChoice.TimesNewRoman ? "froman" : "fmodern";

    /// <summary>Pango family list used on screen. Times New Roman falls back to the bundled Liberation Serif.</summary>
    public static string PangoFamily(FontChoice f) => f switch
    {
        FontChoice.TimesNewRoman => "Times New Roman,Liberation Serif,serif",
        FontChoice.Typewriter => "Courier Prime,monospace",
        FontChoice.Terminal => "VT323,monospace",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    /// <summary>Point size on screen. VT323 is drawn small for its size, so it gets a bigger one.</summary>
    public static int ScreenPoints(FontChoice f) => f == FontChoice.Terminal ? 26 : 19;

    /// <summary>Point size written to the RTF file.</summary>
    public static int FilePoints(FontChoice f) => f == FontChoice.Terminal ? 16 : 12;

    /// <summary>Best match for a font name read from an RTF font table.</summary>
    public static FontChoice FromName(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant();
        if (n.Contains("vt323") || n.Contains("terminal") || n.Contains("vt100")) return FontChoice.Terminal;
        if (n.Contains("courier") || n.Contains("typewriter") || n.Contains("mono")) return FontChoice.Typewriter;
        return FontChoice.TimesNewRoman;
    }
}
