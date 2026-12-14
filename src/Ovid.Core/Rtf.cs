using System.Globalization;
using System.Text;

namespace Ovid.Core;

/// <summary>Writes an <see cref="OvidDocument"/> as RTF that Word, LibreOffice and Ovid can all open.</summary>
public static class RtfWriter
{
    public static string Write(OvidDocument doc)
    {
        var sb = new StringBuilder();
        int fontIndex = Array.IndexOf(FontChoices.All, doc.Font);
        sb.Append(@"{\rtf1\ansi\ansicpg1252\deff").Append(fontIndex).Append(@"\uc1").Append("\r\n");
        sb.Append(@"{\fonttbl");
        for (int i = 0; i < FontChoices.All.Length; i++)
        {
            var f = FontChoices.All[i];
            sb.Append(@"{\f").Append(i).Append('\\').Append(FontChoices.RtfFamily(f))
              .Append(@"\fcharset0 ").Append(FontChoices.RtfName(f)).Append(";}");
        }
        sb.Append("}\r\n");
        sb.Append(@"{\*\generator Ovid;}").Append("\r\n");
        sb.Append(@"\viewkind4\pard\plain\f").Append(fontIndex)
          .Append(@"\fs").Append(FontChoices.FilePoints(doc.Font) * 2).Append(' ');

        bool b = false, i2 = false, u = false;
        foreach (var run in doc.Runs)
        {
            if (run.Bold != b) { sb.Append(run.Bold ? @"\b " : @"\b0 "); b = run.Bold; }
            if (run.Italic != i2) { sb.Append(run.Italic ? @"\i " : @"\i0 "); i2 = run.Italic; }
            if (run.Underline != u) { sb.Append(run.Underline ? @"\ul " : @"\ulnone "); u = run.Underline; }
            AppendEscaped(sb, run.Text);
        }
        sb.Append("\r\n}\r\n");
        return sb.ToString();
    }

    private static void AppendEscaped(StringBuilder sb, string text)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '\\': sb.Append(@"\\"); break;
                case '{': sb.Append(@"\{"); break;
                case '}': sb.Append(@"\}"); break;
                case '\r': break;
                case '\n': sb.Append(@"\par").Append("\r\n"); break;
                case '\t': sb.Append(@"\tab "); break;
                default:
                    if (c >= 0x20 && c < 0x7f) sb.Append(c);
                    else if (TryAnsi(c, out byte ansi)) sb.Append(@"\'").Append(ansi.ToString("x2"));
                    // Outside Windows-1252: a Unicode escape with a "?" fallback for old readers. The fallback is
                    // written as \'3f rather than a bare "?" because some readers drop the following space otherwise.
                    else sb.Append(@"\u").Append(((short)c).ToString(CultureInfo.InvariantCulture)).Append(@"\'3f");
                    break;
            }
        }
    }

    private static readonly Encoding Ansi = CreateAnsi();

    private static Encoding CreateAnsi()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    /// <summary>Characters in Windows-1252 (accents, curly quotes, dashes) use the classic \'hh form every reader knows.</summary>
    private static bool TryAnsi(char c, out byte b)
    {
        b = 0;
        if (char.IsSurrogate(c)) return false;
        try
        {
            var bytes = Ansi.GetBytes(new[] { c });
            if (bytes.Length != 1 || bytes[0] < 0x80) return false;
            b = bytes[0];
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }
}

/// <summary>
/// Reads the parts of RTF that Ovid cares about: text, bold, italic, underline and the font.
/// Everything else (colours, sizes, pictures, styles) is ignored, so files from Word or LibreOffice open too.
/// </summary>
public static class RtfReader
{
    private static readonly Encoding Cp1252;

    static RtfReader()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Cp1252 = Encoding.GetEncoding(1252);
    }

    // Destinations whose text is never part of the document body.
    private static readonly HashSet<string> SkippedDestinations = new()
    {
        "colortbl", "stylesheet", "info", "pict", "header", "headerl", "headerr", "headerf",
        "footer", "footerl", "footerr", "footerf", "footnote", "fldinst", "xmlnstbl", "listtable",
        "listoverridetable", "rsidtbl", "themedata", "colorschememapping", "latentstyles",
        "datastore", "object", "objdata", "shp", "shpinst", "nonshppict", "bkmkstart", "bkmkend",
        "filetbl", "revtbl", "pgdsctbl", "generator", "annotation", "atnid", "atnauthor",
    };

    private sealed class State
    {
        public bool Bold, Italic, Underline, Skip, FontTable;
        public int Font = -1, UcSkip = 1;
        public State Clone() => (State)MemberwiseClone();
    }

    public static bool LooksLikeRtf(string text) => text.TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal);

    public static OvidDocument Read(string rtf, FontChoice fallbackFont = FontChoice.Typewriter)
    {
        var doc = new OvidDocument { Font = fallbackFont };
        if (!LooksLikeRtf(rtf))
        {
            // Not RTF: treat it as plain text so a .txt file still opens.
            doc.Append(rtf.Replace("\r\n", "\n").Replace('\r', '\n'));
            return doc;
        }

        var fontNames = new Dictionary<int, string>();
        int defaultFont = 0, fontDef = -1, bodyFont = -1;
        var fontName = new StringBuilder();
        var state = new State();
        var stack = new Stack<State>();
        var pendingBytes = new List<byte>();
        int skipChars = 0;

        void FlushBytes()
        {
            if (pendingBytes.Count == 0) return;
            var s = Cp1252.GetString(pendingBytes.ToArray());
            pendingBytes.Clear();
            Emit(s);
        }

        void Emit(string s)
        {
            if (state.Skip) return;
            if (state.FontTable)
            {
                foreach (char c in s)
                {
                    if (c == ';')
                    {
                        if (fontDef >= 0) fontNames[fontDef] = fontName.ToString().Trim();
                        fontName.Clear();
                    }
                    else fontName.Append(c);
                }
                return;
            }
            if (bodyFont < 0 && s.Any(ch => !char.IsWhiteSpace(ch))) bodyFont = state.Font >= 0 ? state.Font : defaultFont;
            doc.Append(s, state.Bold, state.Italic, state.Underline);
        }

        int i = 0, n = rtf.Length;
        bool starNext = false;
        while (i < n)
        {
            char c = rtf[i];
            if (c == '{')
            {
                FlushBytes();
                stack.Push(state);
                state = state.Clone();
                i++;
                continue;
            }
            if (c == '}')
            {
                FlushBytes();
                state = stack.Count > 0 ? stack.Pop() : new State();
                i++;
                continue;
            }
            if (c == '\r' || c == '\n') { i++; continue; }
            if (c != '\\')
            {
                FlushBytes();
                if (skipChars > 0) { skipChars--; i++; continue; }
                Emit(c.ToString());
                i++;
                continue;
            }

            // Backslash: a control symbol or control word.
            i++;
            if (i >= n) break;
            char d = rtf[i];
            if (d == '\'')
            {
                if (i + 2 < n && byte.TryParse(rtf.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var bt))
                {
                    if (skipChars > 0) skipChars--;
                    else pendingBytes.Add(bt);
                }
                i += 3;
                continue;
            }
            FlushBytes();
            if (!char.IsAsciiLetter(d))
            {
                i++;
                switch (d)
                {
                    case '\\': case '{': case '}': Emit(d.ToString()); break;
                    case '~': Emit("\u00a0"); break;
                    case '_': Emit("-"); break;
                    case '*': starNext = true; break;
                    case '\r': case '\n': Emit("\n"); break;
                }
                continue;
            }

            int start = i;
            while (i < n && char.IsAsciiLetter(rtf[i])) i++;
            string word = rtf[start..i];
            int? param = null;
            if (i < n && (rtf[i] == '-' || char.IsAsciiDigit(rtf[i])))
            {
                int ps = i;
                i++;
                while (i < n && char.IsAsciiDigit(rtf[i])) i++;
                if (int.TryParse(rtf.AsSpan(ps, i - ps), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var p)) param = p;
            }
            if (i < n && rtf[i] == ' ') i++;

            bool wasStar = starNext;
            starNext = false;
            HandleWord(word, param, wasStar);
        }
        FlushBytes();

        void HandleWord(string word, int? param, bool ignorable)
        {
            bool on = param != 0;
            switch (word)
            {
                case "fonttbl": state.FontTable = true; return;
                case "deff": defaultFont = param ?? 0; return;
                case "f":
                    if (state.FontTable) { fontDef = param ?? 0; fontName.Clear(); }
                    else state.Font = param ?? 0;
                    return;
                case "b": state.Bold = on; return;
                case "i": state.Italic = on; return;
                case "ul": case "uld": case "uldb": case "ulw": case "ulth": case "uldash": case "ulwave":
                    state.Underline = on; return;
                case "ulnone": state.Underline = false; return;
                case "plain": state.Bold = state.Italic = state.Underline = false; return;
                case "par": case "line": case "sect": case "page": Emit("\n"); return;
                case "tab": Emit("\t"); return;
                case "emdash": Emit("\u2014"); return;
                case "endash": Emit("\u2013"); return;
                case "lquote": Emit("\u2018"); return;
                case "rquote": Emit("\u2019"); return;
                case "ldblquote": Emit("\u201c"); return;
                case "rdblquote": Emit("\u201d"); return;
                case "bullet": Emit("\u2022"); return;
                case "uc": state.UcSkip = param ?? 1; return;
                case "u":
                    if (param is int code)
                    {
                        Emit(((char)(code < 0 ? code + 65536 : code)).ToString());
                        skipChars = state.UcSkip;
                    }
                    return;
            }
            if (SkippedDestinations.Contains(word) || ignorable)
                state.Skip = true;
        }

        if (bodyFont < 0) bodyFont = defaultFont;
        if (fontNames.TryGetValue(bodyFont, out var name)) doc.Font = FontChoices.FromName(name);
        return doc;
    }
}
