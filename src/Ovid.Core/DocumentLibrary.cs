using System.Text;

namespace Ovid.Core;

public sealed record LibraryEntry(string Path, string Name, DateTime Modified);

/// <summary>Reads and writes documents in the save folder.</summary>
public sealed class DocumentLibrary
{
    public string Directory { get; }

    public DocumentLibrary(string directory) => Directory = directory;

    /// <summary>The .rtf (and .txt) files in the folder, newest first.</summary>
    public IReadOnlyList<LibraryEntry> List()
    {
        if (!System.IO.Directory.Exists(Directory)) return Array.Empty<LibraryEntry>();
        return new DirectoryInfo(Directory).EnumerateFiles()
            .Where(f => f.Extension.Equals(".rtf", StringComparison.OrdinalIgnoreCase)
                     || f.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Name.StartsWith('.'))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => new LibraryEntry(f.FullName, System.IO.Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime))
            .ToList();
    }

    /// <summary>Turns what the writer typed into a safe file name ending in .rtf.</summary>
    public static string ToFileName(string title)
    {
        var sb = new StringBuilder();
        foreach (char c in title.Trim())
            sb.Append(c == '/' || c == '\\' || c == '\0' || char.IsControl(c) ? '-' : c);
        var name = sb.ToString().Trim().TrimStart('.');
        if (name.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length == 0) name = "Untitled";
        if (name.Length > 120) name = name[..120];
        return name + ".rtf";
    }

    /// <summary>A default title for a new document, e.g. "Untitled 2026-12-14 15.45".</summary>
    public static string DefaultTitle(DateTime now) => $"Untitled {now:yyyy-MM-dd HH.mm}";

    /// <summary>Full path for a title, adding " (2)", " (3)"… if that name is already taken.</summary>
    public string UniquePathFor(string title)
    {
        var file = ToFileName(title);
        var stem = System.IO.Path.GetFileNameWithoutExtension(file);
        var path = System.IO.Path.Combine(Directory, file);
        for (int k = 2; File.Exists(path); k++)
            path = System.IO.Path.Combine(Directory, $"{stem} ({k}).rtf");
        return path;
    }

    public static OvidDocument Load(string path, FontChoice fallbackFont)
    {
        var bytes = File.ReadAllBytes(path);
        // RTF is 7-bit text with escapes; anything else is read as UTF-8 plain text.
        var text = Encoding.Latin1.GetString(bytes);
        if (!RtfReader.LooksLikeRtf(text)) text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        return RtfReader.Read(text, fallbackFont);
    }

    /// <summary>Saves atomically: write a temp file, then move it over the old one, so a crash never leaves half a file.</summary>
    public static void Save(OvidDocument doc, string path)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var tmp = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "." + System.IO.Path.GetFileName(path) + ".tmp");
        File.WriteAllText(tmp, RtfWriter.Write(doc), Encoding.ASCII);
        File.Move(tmp, path, overwrite: true);
    }
}
