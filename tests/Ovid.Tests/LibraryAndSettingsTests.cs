using Ovid.Core;

namespace Ovid.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ovid-test-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose() => Directory.Delete(Path, recursive: true);
}

public class LibraryTests
{
    [Theory]
    [InlineData("My Story", "My Story.rtf")]
    [InlineData("  spaced  ", "spaced.rtf")]
    [InlineData("a/b\\c", "a-b-c.rtf")]
    [InlineData("chapter.rtf", "chapter.rtf")]
    [InlineData("", "Untitled.rtf")]
    [InlineData("../../etc/passwd", "-..-etc-passwd.rtf")]
    public void FileNamesAreSafe(string title, string expected) => Assert.Equal(expected, DocumentLibrary.ToFileName(title));

    [Fact]
    public void DefaultTitleUsesDateAndTime()
        => Assert.Equal("Untitled 2026-12-14 15.45", DocumentLibrary.DefaultTitle(new DateTime(2026, 12, 14, 15, 45, 0)));

    [Fact]
    public void UniquePathAddsNumbers()
    {
        using var dir = new TempDir();
        var lib = new DocumentLibrary(dir.Path);
        var first = lib.UniquePathFor("Draft");
        File.WriteAllText(first, "x");
        var second = lib.UniquePathFor("Draft");
        File.WriteAllText(second, "x");
        Assert.EndsWith("Draft.rtf", first);
        Assert.EndsWith("Draft (2).rtf", second);
        Assert.EndsWith("Draft (3).rtf", lib.UniquePathFor("Draft"));
    }

    [Fact]
    public void SaveAndLoadThroughTheFolder()
    {
        using var dir = new TempDir();
        var lib = new DocumentLibrary(System.IO.Path.Combine(dir.Path, "not-yet-created"));
        var doc = new OvidDocument { Font = FontChoice.TimesNewRoman };
        doc.Append("Hello ");
        doc.Append("world", bold: true, italic: true);

        var path = lib.UniquePathFor("Greeting");
        DocumentLibrary.Save(doc, path);
        var back = DocumentLibrary.Load(path, FontChoice.Terminal);

        Assert.Equal(doc.Runs, back.Runs);
        Assert.Equal(FontChoice.TimesNewRoman, back.Font);
        Assert.Single(Directory.GetFiles(lib.Directory));   // no temp file left behind
    }

    [Fact]
    public void LoadsUtf8TextFiles()
    {
        using var dir = new TempDir();
        var path = System.IO.Path.Combine(dir.Path, "notes.txt");
        File.WriteAllText(path, "naïve café — ok");
        Assert.Equal("naïve café — ok", DocumentLibrary.Load(path, FontChoice.Typewriter).PlainText);
    }

    [Fact]
    public void ListShowsDocumentsNewestFirst()
    {
        using var dir = new TempDir();
        var lib = new DocumentLibrary(dir.Path);
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "old.rtf"), "");
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "new.rtf"), "");
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "notes.txt"), "");
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "photo.jpg"), "");
        File.WriteAllText(System.IO.Path.Combine(dir.Path, ".hidden.rtf.tmp"), "");
        File.SetLastWriteTimeUtc(System.IO.Path.Combine(dir.Path, "old.rtf"), DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(System.IO.Path.Combine(dir.Path, "notes.txt"), DateTime.UtcNow.AddDays(-1));

        Assert.Equal(new[] { "new", "notes", "old" }, lib.List().Select(e => e.Name));
    }

    [Fact]
    public void ListOfMissingFolderIsEmpty()
        => Assert.Empty(new DocumentLibrary("/nonexistent/ovid/folder").List());
}

public class SettingsTests
{
    [Fact]
    public void DefaultsWhenNoFile()
    {
        using var dir = new TempDir();
        var s = new SettingsStore(System.IO.Path.Combine(dir.Path, "settings.json")).Load();
        Assert.Equal(OvidSettings.DefaultSaveDirectory, s.SaveDirectory);
        Assert.EndsWith(System.IO.Path.Combine("Documents", "Ovid"), s.SaveDirectory);
        Assert.Equal(5, s.AutosaveMinutes);
    }

    [Fact]
    public void SavesAndLoads()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(System.IO.Path.Combine(dir.Path, "sub", "settings.json"));
        store.Save(new OvidSettings { SaveDirectory = "/tmp/elsewhere", Font = FontChoice.Terminal });
        var s = store.Load();
        Assert.Equal("/tmp/elsewhere", s.SaveDirectory);
        Assert.Equal(FontChoice.Terminal, s.Font);
        Assert.Contains("\"Terminal\"", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void BrokenFileFallsBackToDefaults()
    {
        using var dir = new TempDir();
        var path = System.IO.Path.Combine(dir.Path, "settings.json");
        File.WriteAllText(path, "{ not json");
        Assert.Equal(OvidSettings.DefaultSaveDirectory, new SettingsStore(path).Load().SaveDirectory);
    }
}

public class UndoTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0);

    [Fact]
    public void TypingBurstIsOneStep()
    {
        var h = new UndoHistory<string>(groupWindow: TimeSpan.FromSeconds(1));
        string state = "";
        foreach (var (ch, i) in "hello".Select((c, i) => (c, i)))
        {
            h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0.AddMilliseconds(100 * i), () => state);
            state += ch;
        }
        Assert.True(h.TryUndo(state, out var prev));
        Assert.Equal("", prev);
        Assert.False(h.CanUndo);
        Assert.True(h.TryRedo(prev, out var next));
        Assert.Equal("hello", next);
    }

    [Fact]
    public void PauseOrKindChangeStartsNewStep()
    {
        var h = new UndoHistory<string>(groupWindow: TimeSpan.FromSeconds(1));
        Assert.True(h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0, () => "a"));
        Assert.False(h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0.AddMilliseconds(500), () => "b"));
        Assert.True(h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0.AddSeconds(3), () => "c"));
        Assert.True(h.BeforeEdit(UndoHistory<string>.EditKind.Delete, T0.AddSeconds(3.1), () => "d"));
        Assert.True(h.BeforeEdit(UndoHistory<string>.EditKind.Format, T0.AddSeconds(3.2), () => "e"));
        Assert.True(h.BeforeEdit(UndoHistory<string>.EditKind.Format, T0.AddSeconds(3.3), () => "f"));
    }

    [Fact]
    public void NewEditClearsRedo()
    {
        var h = new UndoHistory<string>();
        h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0, () => "a");
        h.TryUndo("ab", out _);
        Assert.True(h.CanRedo);
        h.BeforeEdit(UndoHistory<string>.EditKind.Insert, T0.AddSeconds(5), () => "a");
        Assert.False(h.CanRedo);
    }

    [Fact]
    public void CapacityDropsOldestSteps()
    {
        var h = new UndoHistory<int>(capacity: 3);
        for (int i = 0; i < 5; i++) h.BeforeEdit(UndoHistory<int>.EditKind.Format, T0, () => i);
        var seen = new List<int>();
        int cur = 99;
        while (h.TryUndo(cur, out var p)) { seen.Add(p); cur = p; }
        Assert.Equal(new[] { 4, 3, 2 }, seen);
    }
}
