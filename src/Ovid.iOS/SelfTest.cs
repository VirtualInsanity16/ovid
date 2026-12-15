using Foundation;
using Ovid.Core;
using UIKit;

namespace Ovid.iOS;

/// <summary>
/// Checks run inside the real app on the iOS Simulator when it is started with -OvidSelfTest
/// (the GitHub build does this). Results go to Library/Caches/ovid-selftest.txt, ending in
/// "RESULT: PASS" or "RESULT: FAIL".
/// </summary>
internal static class SelfTest
{
    public static async Task RunAsync(EditorViewController editor)
    {
        var log = new List<string>();
        bool ok = true;

        void Check(string name, bool passed, string detail = "")
        {
            ok &= passed;
            log.Add((passed ? "PASS " : "FAIL ") + name + (passed || detail.Length == 0 ? "" : ": " + detail));
        }

        static string Describe(OvidDocument d) =>
            d.Font + " " + string.Join("|", d.Runs.Select(r => (r.Bold ? "B" : "") + (r.Italic ? "I" : "") + (r.Underline ? "U" : "") + "[" + r.Text + "]"));

        static bool Same(OvidDocument a, OvidDocument b) => Describe(a) == Describe(b);

        try
        {
            await Task.Delay(500);

            // 1. The three fonts are present.
            foreach (var f in FontChoices.All)
                Check($"font {f} is available", Theme.HasFont(f));

            // 2. Ovid's document model survives the trip to UIKit's attributed text and back, in every font.
            foreach (var f in FontChoices.All)
            {
                var doc = new OvidDocument { Font = f };
                doc.Append("Plain, ");
                doc.Append("bold", bold: true);
                doc.Append(", ");
                doc.Append("italic", italic: true);
                doc.Append(", ");
                doc.Append("underlined", underline: true);
                doc.Append(" and ");
                doc.Append("all three", true, true, true);
                doc.Append(".\nCafé — “quotes” and an emoji 🏛️\n");
                var back = RichText.FromAttributed(RichText.ToAttributed(doc), f);
                Check($"round trip in {f}", Same(doc, back), Describe(back));
            }

            // 3. Bold on a selection, then undo and redo it.
            var plain = new OvidDocument { Font = FontChoice.Typewriter };
            plain.Append("Hello brave new world");
            editor.ShowForTest(plain);
            var tv = editor.TextView;
            tv.SelectedRange = new NSRange(6, 5);
            editor.ToggleStyle(StyleKind.Bold);
            await Task.Delay(100);
            var bolded = editor.CurrentDocument();
            Check("bold a selection", Describe(bolded) == "Typewriter [Hello ]|B[brave]|[ new world]", Describe(bolded));

            tv.SelectedRange = new NSRange(6, 9);   // "brave new": partly bold, so Bold turns it all on
            editor.ToggleStyle(StyleKind.Bold);
            await Task.Delay(100);
            Check("bold a partly bold selection", Describe(editor.CurrentDocument()) == "Typewriter [Hello ]|B[brave new]|[ world]", Describe(editor.CurrentDocument()));
            editor.ToggleStyle(StyleKind.Bold);       // all bold now, so Bold turns it off
            await Task.Delay(100);
            Check("unbold a selection", Describe(editor.CurrentDocument()) == "Typewriter [Hello brave new world]", Describe(editor.CurrentDocument()));

            var um = tv.UndoManager;
            Check("undo is available", um?.CanUndo == true);
            um?.Undo();
            await Task.Delay(100);
            Check("undo restores bold", Describe(editor.CurrentDocument()) == "Typewriter [Hello ]|B[brave new]|[ world]", Describe(editor.CurrentDocument()));
            um?.Redo();
            await Task.Delay(100);
            Check("redo removes it again", Describe(editor.CurrentDocument()) == "Typewriter [Hello brave new world]", Describe(editor.CurrentDocument()));

            // 4. With nothing selected, B/I/U change what you type next.
            tv.SelectedRange = new NSRange(tv.TextStorage.Length, 0);
            editor.ToggleStyle(StyleKind.Italic);
            editor.ToggleStyle(StyleKind.Underline);
            tv.InsertText(" again");
            await Task.Delay(100);
            Check("typing after Italic+Underline", Describe(editor.CurrentDocument()) == "Typewriter [Hello brave new world]|IU[ again]", Describe(editor.CurrentDocument()));

            // 5. Typing on an emptied page keeps the green glow.
            editor.ShowForTest(new OvidDocument { Font = FontChoice.Terminal });
            tv.InsertText("glow");
            await Task.Delay(100);
            var attrs = tv.TextStorage.GetAttributes(0, out _);
            Check("new text glows", attrs?[UIStringAttributeKey.Shadow] != null && attrs?[UIStringAttributeKey.ForegroundColor] != null);

            // 6. Switching font keeps the formatting.
            editor.ShowForTest(bolded);
            editor.SetFont(FontChoice.Terminal);
            await Task.Delay(100);
            Check("font switch keeps bold", Describe(editor.CurrentDocument()) == "Terminal [Hello ]|B[brave]|[ new world]", Describe(editor.CurrentDocument()));
            editor.SetFont(FontChoice.TimesNewRoman);

            // 7. Save to the Documents folder (what the Files app shows) and read it back.
            var path = editor.Library.UniquePathFor("Ovid self-test");
            var saved = editor.CurrentDocument();
            DocumentLibrary.Save(saved, path);
            Check("file saved in Documents", File.Exists(path) && path.StartsWith(EditorViewController.DocumentsDirectory()), path);
            var loaded = DocumentLibrary.Load(path, FontChoice.Typewriter);
            Check("file reads back the same", Same(saved, loaded), Describe(loaded));
            Check("document is listed", editor.Library.List().Any(e => e.Path == path));
            File.Delete(path);

            editor.ShowForTest(new OvidDocument { Font = FontChoice.Typewriter });
        }
        catch (Exception e)
        {
            Check("self-test ran without crashing", false, e.ToString());
        }

        log.Add("RESULT: " + (ok ? "PASS" : "FAIL"));
        var caches = NSFileManager.DefaultManager.GetUrls(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)[0].Path!;
        Directory.CreateDirectory(caches);
        File.WriteAllLines(Path.Combine(caches, "ovid-selftest.txt"), log);
        foreach (var line in log) Console.WriteLine("OVID-SELFTEST " + line);
    }
}
