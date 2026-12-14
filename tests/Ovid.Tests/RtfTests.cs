using Ovid.Core;

namespace Ovid.Tests;

public class RtfTests
{
    private static OvidDocument Sample(FontChoice font)
    {
        var doc = new OvidDocument { Font = font };
        doc.Append("Plain start. ");
        doc.Append("bold", bold: true);
        doc.Append(" and ");
        doc.Append("italic", italic: true);
        doc.Append(" and ");
        doc.Append("underlined", underline: true);
        doc.Append(" and ");
        doc.Append("all three", true, true, true);
        doc.Append("\nSecond paragraph with {braces}, a back\\slash,\ta tab, café, em—dash, and 🦉.\n\nLast line.");
        return doc;
    }

    [Theory]
    [InlineData(FontChoice.TimesNewRoman)]
    [InlineData(FontChoice.Typewriter)]
    [InlineData(FontChoice.Terminal)]
    public void RoundTripKeepsTextFormattingAndFont(FontChoice font)
    {
        var original = Sample(font);
        var back = RtfReader.Read(RtfWriter.Write(original), fallbackFont: FontChoice.Typewriter == font ? FontChoice.Terminal : FontChoice.Typewriter);

        Assert.Equal(font, back.Font);
        Assert.Equal(original.PlainText, back.PlainText);
        Assert.Equal(original.Runs, back.Runs);
    }

    [Fact]
    public void WriterProducesPlainAsciiRtf()
    {
        var rtf = RtfWriter.Write(Sample(FontChoice.TimesNewRoman));
        Assert.StartsWith(@"{\rtf1\ansi", rtf);
        Assert.True(rtf.All(c => c < 128), "RTF output should be 7-bit ASCII");
        Assert.Contains(@"\b bold\b0 ", rtf);
        Assert.Contains(@"\i italic\i0 ", rtf);
        Assert.Contains(@"\ul underlined\ulnone ", rtf);
        Assert.Contains(@"\{braces\}", rtf);
        Assert.Contains(@"caf\'e9", rtf);          // é uses the Windows-1252 form
        Assert.Contains(@"em\'97dash", rtf);       // so does the em dash
        Assert.Contains(@"\u-10178\'3f", rtf);     // the owl emoji needs a Unicode escape
        Assert.Contains("Times New Roman", rtf);
        Assert.EndsWith("}\r\n", rtf);
    }

    [Fact]
    public void ReadsWordStyleRtf()
    {
        // Trimmed-down example of what Word / LibreOffice write.
        const string rtf = @"{\rtf1\ansi\ansicpg1252\deff0\nouicompat\deflang1033{\fonttbl{\f0\fnil\fcharset0 Calibri;}{\f1\fmodern\fprq1\fcharset0 Courier New;}}
{\colortbl ;\red255\green0\blue0;}
{\stylesheet{\s0 Normal;}{\s1\b Heading 1;}}
{\info{\title Secret title}{\author Someone}}
{\*\generator Riched20 10.0.19041}\viewkind4\uc1
\pard\sa200\sl276\slmult1\f1\fs22\lang9 Caf\'e9 \b bold\b0  \i ital\i0  \ul under\ulnone  \cf1 red\cf0\par
{\*\bkmkstart x}{\field{\*\fldinst HYPERLINK ""http://x""}{\fldrslt link}}\par
\u8220?quoted\u8221? \emdash\tab end\par
}";
        var doc = RtfReader.Read(rtf);
        Assert.Equal(FontChoice.Typewriter, doc.Font);    // Courier New -> typewriter
        Assert.Equal("Café bold ital under red\nlink\n“quoted” —\tend\n", doc.PlainText);
        Assert.Contains(doc.Runs, r => r.Text == "bold" && r.Bold && !r.Italic);
        Assert.Contains(doc.Runs, r => r.Text == "ital" && r.Italic && !r.Bold);
        Assert.Contains(doc.Runs, r => r.Text == "under" && r.Underline);
        Assert.DoesNotContain("Secret", doc.PlainText);
        Assert.DoesNotContain("HYPERLINK", doc.PlainText);
    }

    [Fact]
    public void GroupsScopeFormatting()
    {
        var doc = RtfReader.Read(@"{\rtf1 a {\b b} c}");
        Assert.Equal(new[] { new TextRun("a "), new TextRun("b", Bold: true), new TextRun(" c") }, doc.Runs);
    }

    [Fact]
    public void PlainTextIsReadAsIs()
    {
        var doc = RtfReader.Read("just words\r\nline two", FontChoice.Terminal);
        Assert.Equal("just words\nline two", doc.PlainText);
        Assert.Equal(FontChoice.Terminal, doc.Font);
    }

    [Fact]
    public void EmptyDocumentRoundTrips()
    {
        var back = RtfReader.Read(RtfWriter.Write(new OvidDocument { Font = FontChoice.Terminal }));
        Assert.Empty(back.Runs);
        Assert.Equal(FontChoice.Terminal, back.Font);
    }

    [Theory]
    [InlineData("Times New Roman", FontChoice.TimesNewRoman)]
    [InlineData("Courier Prime", FontChoice.Typewriter)]
    [InlineData("Courier New", FontChoice.Typewriter)]
    [InlineData("VT323", FontChoice.Terminal)]
    [InlineData("Calibri", FontChoice.TimesNewRoman)]
    public void FontNamesMapToChoices(string name, FontChoice expected) => Assert.Equal(expected, FontChoices.FromName(name));
}
