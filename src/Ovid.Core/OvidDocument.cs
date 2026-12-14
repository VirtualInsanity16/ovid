namespace Ovid.Core;

/// <summary>A stretch of text that shares one set of formatting.</summary>
public sealed record TextRun(string Text, bool Bold = false, bool Italic = false, bool Underline = false)
{
    public bool SameStyle(TextRun other) => Bold == other.Bold && Italic == other.Italic && Underline == other.Underline;
}

/// <summary>An Ovid document: one font for the whole page plus a list of formatted runs.</summary>
public sealed class OvidDocument
{
    public FontChoice Font { get; set; } = FontChoice.Typewriter;
    public List<TextRun> Runs { get; } = new();

    public string PlainText => string.Concat(Runs.Select(r => r.Text));

    /// <summary>Appends a run, merging it into the previous one when the style matches.</summary>
    public void Append(TextRun run)
    {
        if (run.Text.Length == 0) return;
        if (Runs.Count > 0 && Runs[^1].SameStyle(run))
            Runs[^1] = Runs[^1] with { Text = Runs[^1].Text + run.Text };
        else
            Runs.Add(run);
    }

    public void Append(string text, bool bold = false, bool italic = false, bool underline = false)
        => Append(new TextRun(text, bold, italic, underline));
}
