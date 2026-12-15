using CoreGraphics;
using Foundation;
using ObjCRuntime;
using Ovid.Core;
using UIKit;
using UniformTypeIdentifiers;

namespace Ovid.iOS;

/// <summary>
/// Ovid's one screen: a slim toolbar (Open, Save, New, font, B, I, U) over a full-screen green page.
/// Documents are RTF files in the app's Documents folder, which the Files app shows as "On My iPhone › Ovid".
/// </summary>
internal sealed class EditorViewController : UIViewController
{
    private const string FontKey = "OvidFont";
    private const string LastDocumentKey = "OvidLastDocument";
    private static readonly TimeSpan AutosaveEvery = TimeSpan.FromMinutes(5);

    private readonly DocumentLibrary _library = new(DocumentsDirectory());
    private readonly OvidTextView _text = new();
    private readonly UIStackView _bar = new();
    private readonly UILabel _status = new();
    private UIButton _bold = null!, _italic = null!, _underline = null!;
    private readonly UIButton _fontButton = new(UIButtonType.System);

    private FontChoice _font = FontChoice.Typewriter;
    private string? _path;          // null until the page is first saved
    private bool _autoNamed;        // the name was picked by autosave; the next Save asks for a real one
    private bool _dirty;
    private string _savedNote = "";
    private NSTimer? _autosaveTimer, _undimTimer;
    private UIKeyCommand[]? _keyCommands;

    public static string DocumentsDirectory()
    {
        var urls = NSFileManager.DefaultManager.GetUrls(NSSearchPathDirectory.DocumentDirectory, NSSearchPathDomain.User);
        return urls[0].Path!;
    }

    // ───────────────────────────── layout ─────────────────────────────

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = Theme.Background;

        BuildToolbar();

        _status.Font = Theme.Font(FontChoice.Typewriter, 12);
        _status.TextColor = Theme.DimGreen;
        _status.AdjustsFontSizeToFitWidth = true;
        _status.MinimumScaleFactor = 0.75f;

        var rule = new UIView { BackgroundColor = Theme.Border, TranslatesAutoresizingMaskIntoConstraints = false };
        var header = new UIStackView(new UIView[] { _bar, _status })
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 2,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        _text.TranslatesAutoresizingMaskIntoConstraints = false;
        _text.Changed += (_, _) => OnTextChanged();
        _text.SelectionChanged += (_, _) => OnSelectionChanged();

        var scanlines = new ScanlineView { TranslatesAutoresizingMaskIntoConstraints = false };

        View.AddSubviews(_text, header, rule, scanlines);
        var guide = View.ReadableContentGuide;
        var safe = View.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            header.TopAnchor.ConstraintEqualTo(safe.TopAnchor, 6),
            header.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor, 10),
            header.TrailingAnchor.ConstraintLessThanOrEqualTo(safe.TrailingAnchor, -10),
            rule.TopAnchor.ConstraintEqualTo(header.BottomAnchor, 6),
            rule.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            rule.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            rule.HeightAnchor.ConstraintEqualTo(1),
            _text.TopAnchor.ConstraintEqualTo(rule.BottomAnchor),
            _text.LeadingAnchor.ConstraintEqualTo(guide.LeadingAnchor),
            _text.TrailingAnchor.ConstraintEqualTo(guide.TrailingAnchor),
            _text.BottomAnchor.ConstraintEqualTo(View.KeyboardLayoutGuide.TopAnchor),
            scanlines.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            scanlines.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
            scanlines.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            scanlines.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
        });

        var savedFont = NSUserDefaults.StandardUserDefaults.StringForKey(FontKey);
        if (Enum.TryParse<FontChoice>(savedFont, out var f)) _font = f;

        var args = NSProcessInfo.ProcessInfo.Arguments;
        int demo = Array.IndexOf(args, "-OvidDemo");
        if (demo >= 0)
            ShowDemo(demo + 1 < args.Length && Enum.TryParse<FontChoice>(args[demo + 1], out var df) ? df : _font);
        else if (!ReopenLastDocument())
            ShowDocument(new OvidDocument { Font = _font });

        _autosaveTimer = NSTimer.CreateRepeatingScheduledTimer(AutosaveEvery, _ => Autosave());

        if (args.Contains("-OvidSelfTest"))
            _ = SelfTest.RunAsync(this);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        _text.BecomeFirstResponder();
    }

    public override bool PrefersStatusBarHidden() => true;
    public override bool PrefersHomeIndicatorAutoHidden => true;
    public override UIRectEdge PreferredScreenEdgesDeferringSystemGestures => UIRectEdge.Top | UIRectEdge.Bottom;
    public override UIStatusBarStyle PreferredStatusBarStyle() => UIStatusBarStyle.LightContent;

    private void BuildToolbar()
    {
        _bar.Axis = UILayoutConstraintAxis.Horizontal;
        _bar.Alignment = UIStackViewAlignment.Center;
        _bar.Spacing = 2;

        var open = IconButton(Icons.Open(), "Open", ShowOpen);
        var save = IconButton(Icons.Save(), "Save", () => Save());
        var blank = IconButton(Icons.New(), "New", NewDocument);

        _fontButton.ShowsMenuAsPrimaryAction = true;
        _fontButton.AccessibilityLabel = "Font";
        _fontButton.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);

        _bold = StyleButton("B", StyleKind.Bold, "Bold");
        _italic = StyleButton("I", StyleKind.Italic, "Italic");
        _underline = StyleButton("U", StyleKind.Underline, "Underline");

        foreach (var v in new UIView[] { open, save, blank, Gap(), _fontButton, Gap(), _bold, _italic, _underline })
            _bar.AddArrangedSubview(v);
    }

    private static UIView Gap()
    {
        var gap = new UILabel { Text = "│", TextColor = Theme.DarkGreen, Font = UIFont.SystemFontOfSize(18)! };
        gap.IsAccessibilityElement = false;
        return gap;
    }

    private UIButton IconButton(UIImage image, string label, Action tap)
    {
        var b = new UIButton(UIButtonType.Custom);
        b.SetImage(image, UIControlState.Normal);
        b.AccessibilityLabel = label;
        b.TouchUpInside += (_, _) => { Wake(); tap(); };
        Size(b, 38);
        return b;
    }

    private UIButton StyleButton(string letter, StyleKind kind, string label)
    {
        var b = new UIButton(UIButtonType.Custom) { AccessibilityLabel = label };
        b.Layer.CornerRadius = 3;
        b.Layer.BorderWidth = 1;
        b.Layer.BorderColor = UIColor.Clear.CGColor;
        b.Tag = (int)kind;
        b.TouchUpInside += (_, _) => { Wake(); ToggleStyle(kind); };
        Size(b, 36);
        SetStyleButton(b, kind, false);
        return b;
    }

    private static void Size(UIView v, nfloat side)
    {
        v.TranslatesAutoresizingMaskIntoConstraints = false;
        v.WidthAnchor.ConstraintEqualTo(side).Active = true;
        v.HeightAnchor.ConstraintEqualTo(side).Active = true;
    }

    private static void SetStyleButton(UIButton b, StyleKind kind, bool active)
    {
        var font = Theme.Font(FontChoice.Typewriter, kind == StyleKind.Bold, kind == StyleKind.Italic, out _, out _, 19);
        var color = active ? Theme.Background : Theme.Green;
        var attrs = new UIStringAttributes { Font = font, ForegroundColor = color };
        if (kind == StyleKind.Underline) attrs.UnderlineStyle = NSUnderlineStyle.Single;
        if (!active) attrs.Shadow = Theme.Glow();
        b.SetAttributedTitle(new NSAttributedString(kind switch { StyleKind.Bold => "B", StyleKind.Italic => "I", _ => "U" }, attrs), UIControlState.Normal);
        b.BackgroundColor = active ? Theme.Green : UIColor.Clear;
        b.AccessibilityTraits = active ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected : UIAccessibilityTrait.Button;
    }

    private void UpdateFontButton()
    {
        var cfg = UIButtonConfiguration.PlainButtonConfiguration;
        cfg.ContentInsets = new NSDirectionalEdgeInsets(4, 8, 4, 8);
        cfg.AttributedTitle = new NSAttributedString(FontChoices.Label(_font) + " ▾", new UIStringAttributes
        {
            Font = Theme.Font(_font, _font == FontChoice.Terminal ? 22 : 16),
            ForegroundColor = Theme.Green,
            Shadow = Theme.Glow(),
        });
        _fontButton.Configuration = cfg;
        _fontButton.Menu = UIMenu.Create(FontChoices.All.Select(choice =>
        {
            var action = UIAction.Create(FontChoices.Label(choice), null, null, _ => SetFont(choice));
            action.State = choice == _font ? UIMenuElementState.On : UIMenuElementState.Off;
            return (UIMenuElement)action;
        }).ToArray());
    }

    // ───────────────────────────── the page ─────────────────────────────

    private void ShowDocument(OvidDocument doc)
    {
        _font = doc.Font;
        _text.FontChoice = _font;
        _text.Font = Theme.Font(_font, Theme.PointSize(_font));
        _text.TextColor = Theme.Green;
        _text.AttributedText = RichText.ToAttributed(doc);
        _text.SelectedRange = new NSRange(_text.AttributedText.Length, 0);
        ResetTypingStyle(default);
        _text.UndoManager?.RemoveAllActions();
        _text.ScrollRangeToVisible(_text.SelectedRange);
        UpdateFontButton();
        UpdateStyleButtons();
        UpdateStatus();
    }

    /// <summary>The page as Ovid's document model, ready to save.</summary>
    internal OvidDocument CurrentDocument() => RichText.FromAttributed(_text.AttributedText ?? new NSAttributedString(""), _font);

    internal void ShowForTest(OvidDocument doc)
    {
        _path = null;
        _autoNamed = false;
        _dirty = false;
        ShowDocument(doc);
    }

    internal OvidTextView TextView => _text;
    internal FontChoice CurrentFont => _font;
    internal DocumentLibrary Library => _library;

    private void ResetTypingStyle(Style style) => _text.TypingAttributes2 = RichText.Attributes(_font, style);

    private Style TypingStyle() => RichText.StyleOf(_text.TypingAttributes2);

    private void OnTextChanged()
    {
        _dirty = true;
        // UIKit forgets Ovid's look when the page is emptied; put it back so the next letter still glows.
        if (_text.TextStorage.Length == 0 || _text.TypingAttributes2?[UIStringAttributeKey.Shadow] == null)
            ResetTypingStyle(TypingStyle());
        DimToolbar();
        UpdateStatus();
    }

    private void OnSelectionChanged()
    {
        if (_text.TypingAttributes2?[UIStringAttributeKey.Shadow] == null)
            ResetTypingStyle(TypingStyle());
        UpdateStyleButtons();
    }

    /// <summary>Lit buttons show the style of the selection, or of what you'll type next.</summary>
    private void UpdateStyleButtons()
    {
        Style s;
        var sel = _text.SelectedRange;
        if (sel.Length > 0)
        {
            var parts = RichText.StylesIn(_text.TextStorage, sel);
            s = new Style(parts.All(p => p.Style.Bold), parts.All(p => p.Style.Italic), parts.All(p => p.Style.Underline));
        }
        else s = TypingStyle();
        SetStyleButton(_bold, StyleKind.Bold, s.Bold);
        SetStyleButton(_italic, StyleKind.Italic, s.Italic);
        SetStyleButton(_underline, StyleKind.Underline, s.Underline);
    }

    /// <summary>
    /// With text selected, B/I/U change the selection (all on, or all off if it already all has it).
    /// Otherwise they change what you type next.
    /// </summary>
    internal void ToggleStyle(StyleKind kind)
    {
        var sel = _text.SelectedRange;
        if (sel.Length == 0)
        {
            var st = TypingStyle();
            ResetTypingStyle(st.With(kind, !st.Get(kind)));
            UpdateStyleButtons();
            return;
        }

        var storage = _text.TextStorage;
        var parts = RichText.StylesIn(storage, sel);
        bool turnOn = !parts.All(p => p.Style.Get(kind));
        var replacement = new NSMutableAttributedString(storage.Substring(sel.Location, sel.Length));
        foreach (var (range, style) in parts)
            replacement.SetAttributes(RichText.Attributes(_font, style.With(kind, turnOn)), new NSRange(range.Location - sel.Location, range.Length));
        ReplaceWithUndo(sel, replacement, kind.ToString());
    }

    /// <summary>Swaps in restyled text and records it so Undo and Redo (Cmd+Z, or shake) can put it back.</summary>
    private void ReplaceWithUndo(NSRange range, NSAttributedString replacement, string actionName)
    {
        var storage = _text.TextStorage;
        var previous = storage.Substring(range.Location, range.Length);
        storage.BeginEditing();
        storage.Replace(range, replacement);
        storage.EndEditing();
        _text.SelectedRange = range;

        var undo = _text.UndoManager;
        if (undo != null)
        {
            undo.RegisterUndo(this, _ => ReplaceWithUndo(range, previous, actionName));
            undo.SetActionName(actionName);
        }
        _dirty = true;
        UpdateStyleButtons();
        UpdateStatus();
    }

    internal void SetFont(FontChoice choice)
    {
        if (choice == _font) return;
        var sel = _text.SelectedRange;
        var typing = TypingStyle();
        bool hadText = (_text.AttributedText?.Length ?? 0) > 0;
        _font = choice;
        _text.FontChoice = choice;
        _text.Font = Theme.Font(choice, Theme.PointSize(choice));
        _text.AttributedText = RichText.Restyle(_text.AttributedText ?? new NSAttributedString(""), choice);
        _text.SelectedRange = sel;
        ResetTypingStyle(typing);
        _text.UndoManager?.RemoveAllActions();
        NSUserDefaults.StandardUserDefaults.SetString(choice.ToString(), FontKey);
        if (hadText) _dirty = true;
        UpdateFontButton();
        UpdateStatus();
        _text.SetNeedsLayout();
    }

    // ───────────────────────────── toolbar fade ─────────────────────────────

    private void DimToolbar()
    {
        if (_bar.Alpha > 0.5f)
            UIView.Animate(0.4, () => { _bar.Alpha = 0.25f; _status.Alpha = 0.25f; });
        _undimTimer?.Invalidate();
        _undimTimer = NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(3), _ => Wake());
    }

    private void Wake()
    {
        _undimTimer?.Invalidate();
        if (_bar.Alpha < 1)
            UIView.Animate(0.3, () => { _bar.Alpha = 1; _status.Alpha = 1; });
    }

    private void UpdateStatus()
    {
        string name = _path != null ? Path.GetFileNameWithoutExtension(_path) : "Untitled";
        int words = RichText.WordCount(_text.TextStorage.Value ?? "");
        string state = _dirty ? (_path == null ? "not saved" : "unsaved changes") : _savedNote;
        _status.Text = string.Join("  ·  ", new[] { name, $"{words:N0} words", state }.Where(s => s.Length > 0));
    }

    // ───────────────────────────── saving ─────────────────────────────

    /// <summary>Save button / Ctrl+S. The first time (or after an autosave picked the name) it asks for a name.</summary>
    internal void Save()
    {
        if (_path != null && !_autoNamed)
        {
            WriteTo(_path, "Saved");
            return;
        }
        var suggested = _path != null ? Path.GetFileNameWithoutExtension(_path) : DocumentLibrary.DefaultTitle(DateTime.Now);
        var alert = UIAlertController.Create("Save", "Name this piece of writing", UIAlertControllerStyle.Alert);
        alert.AddTextField(tf =>
        {
            tf.Text = suggested;
            tf.ClearButtonMode = UITextFieldViewMode.WhileEditing;
            tf.AutocapitalizationType = UITextAutocapitalizationType.Sentences;
            tf.ReturnKeyType = UIReturnKeyType.Done;
        });
        alert.AddAction(UIAlertAction.Create("Cancel", UIAlertActionStyle.Cancel, _ => _text.BecomeFirstResponder()));
        alert.AddAction(UIAlertAction.Create("Save", UIAlertActionStyle.Default, _ =>
        {
            var title = alert.TextFields?[0].Text ?? "";
            if (string.IsNullOrWhiteSpace(title)) title = suggested;
            var autoPath = _autoNamed ? _path : null;
            string target = autoPath != null && DocumentLibrary.ToFileName(title) == Path.GetFileName(autoPath)
                ? autoPath
                : _library.UniquePathFor(title);
            if (WriteTo(target, "Saved"))
            {
                // The autosaved copy now lives under its real name.
                if (autoPath != null && autoPath != target && File.Exists(autoPath)) File.Delete(autoPath);
                _autoNamed = false;
                UpdateStatus();
            }
            _text.BecomeFirstResponder();
        }));
        Present(alert);
    }

    private bool WriteTo(string path, string verb)
    {
        try
        {
            DocumentLibrary.Save(CurrentDocument(), path);
            _path = path;
            _dirty = false;
            _savedNote = $"{verb} {DateTime.Now:h:mm tt}";
            NSUserDefaults.StandardUserDefaults.SetString(Path.GetFileName(path), LastDocumentKey);
            UpdateStatus();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Couldn't save", e.Message);
            return false;
        }
    }

    /// <summary>Every five minutes. A page with no name yet is saved as "Untitled &lt;date&gt; &lt;time&gt;".</summary>
    internal void Autosave()
    {
        if (!_dirty) return;
        if (_path == null)
        {
            if (_text.TextStorage.Length == 0) return;
            _path = _library.UniquePathFor(DocumentLibrary.DefaultTitle(DateTime.Now));
            _autoNamed = true;
        }
        WriteTo(_path, "Autosaved");
    }

    /// <summary>Called when the app goes to the background, where iOS may close it without warning.</summary>
    public void SaveBeforeLeaving() => Autosave();

    private bool ReopenLastDocument()
    {
        var name = NSUserDefaults.StandardUserDefaults.StringForKey(LastDocumentKey);
        if (string.IsNullOrEmpty(name)) return false;
        var path = Path.Combine(_library.Directory, name);
        return File.Exists(path) && Load(path, quiet: true);
    }

    internal bool Load(string path, bool quiet = false)
    {
        try
        {
            var doc = DocumentLibrary.Load(path, _font);
            _path = path;
            _autoNamed = false;
            _dirty = false;
            _savedNote = "";
            ShowDocument(doc);
            NSUserDefaults.StandardUserDefaults.SetString(Path.GetFileName(path), LastDocumentKey);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!quiet) ShowError("Couldn't open", e.Message);
            return false;
        }
    }

    /// <summary>New button / Ctrl+N: keeps what you wrote (saving it first), then gives you a blank page.</summary>
    internal void NewDocument()
    {
        if (_dirty && _text.TextStorage.Length > 0)
        {
            if (_path == null) Autosave();
            else WriteTo(_path, "Saved");
        }
        _path = null;
        _autoNamed = false;
        _dirty = false;
        _savedNote = "";
        NSUserDefaults.StandardUserDefaults.RemoveObject(LastDocumentKey);
        ShowDocument(new OvidDocument { Font = _font });
        _text.BecomeFirstResponder();
    }

    private void ShowOpen()
    {
        if (_dirty && _text.TextStorage.Length > 0)
        {
            if (_path == null) Autosave();
            else WriteTo(_path, "Saved");
        }
        var list = new DocumentListController(_library, path => { Load(path); _text.BecomeFirstResponder(); }, ShowImport);
        var nav = new UINavigationController(list) { ModalPresentationStyle = UIModalPresentationStyle.FormSheet };
        nav.OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;
        nav.View!.TintColor = Theme.Green;
        Present(nav);
    }

    /// <summary>Copies an .rtf or .txt file from iCloud Drive or elsewhere in Files into Ovid's folder and opens it.</summary>
    private void ShowImport()
    {
        var picker = new UIDocumentPickerViewController(new[] { UTTypes.Rtf, UTTypes.PlainText }, true)
        {
            AllowsMultipleSelection = false,
            OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark,
        };
        picker.DidPickDocumentAtUrls += (_, e) =>
        {
            var url = e.Urls.FirstOrDefault();
            if (url?.Path == null) return;
            try
            {
                var doc = DocumentLibrary.Load(url.Path, _font);
                var target = _library.UniquePathFor(Path.GetFileNameWithoutExtension(url.Path));
                DocumentLibrary.Save(doc, target);
                Load(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowError("Couldn't open", ex.Message);
            }
        };
        Present(picker);
    }

    private void Present(UIViewController vc)
    {
        if (vc is UIAlertController) vc.View!.TintColor = Theme.Green;
        var top = (UIViewController)this;
        while (top.PresentedViewController != null) top = top.PresentedViewController;
        top.PresentViewController(vc, true, null);
    }

    private void ShowError(string title, string message)
    {
        var alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        Present(alert);
    }

    // ───────────────────────────── hardware keyboard ─────────────────────────────

    // With a keyboard attached (Bluetooth, or an iPad keyboard case), the Linux shortcuts work with
    // either Ctrl or Cmd. There is no Ctrl+Q: iOS apps cannot close themselves; swipe up to leave.
    public override UIKeyCommand[] KeyCommands => _keyCommands ??= new[]
    {
        ("s", "ovidSave:", "Save"), ("o", "ovidOpen:", "Open"), ("n", "ovidNew:", "New"),
        ("b", "ovidBold:", "Bold"), ("i", "ovidItalic:", "Italic"), ("u", "ovidUnderline:", "Underline"),
    }.SelectMany(k => new[] { UIKeyModifierFlags.Control, UIKeyModifierFlags.Command }.Select(mod =>
    {
        var c = UIKeyCommand.Create(new NSString(k.Item1), mod, new Selector(k.Item2));
        c.Title = k.Item3;
        c.WantsPriorityOverSystemBehavior = true;
        return c;
    })).Concat(new[]
    {
        UIKeyCommand.Create(new NSString("z"), UIKeyModifierFlags.Control, new Selector("ovidUndo:")),
        UIKeyCommand.Create(new NSString("y"), UIKeyModifierFlags.Control, new Selector("ovidRedo:")),
        UIKeyCommand.Create(new NSString("z"), UIKeyModifierFlags.Control | UIKeyModifierFlags.Shift, new Selector("ovidRedo:")),
    }).ToArray();

    [Export("ovidSave:")] private void SaveKey(UIKeyCommand _) => Save();
    [Export("ovidOpen:")] private void OpenKey(UIKeyCommand _) => ShowOpen();
    [Export("ovidNew:")] private void NewKey(UIKeyCommand _) => NewDocument();
    [Export("ovidBold:")] private void BoldKey(UIKeyCommand _) => ToggleStyle(StyleKind.Bold);
    [Export("ovidItalic:")] private void ItalicKey(UIKeyCommand _) => ToggleStyle(StyleKind.Italic);
    [Export("ovidUnderline:")] private void UnderlineKey(UIKeyCommand _) => ToggleStyle(StyleKind.Underline);
    [Export("ovidUndo:")] private void UndoKey(UIKeyCommand _) { if (_text.UndoManager?.CanUndo == true) _text.UndoManager.Undo(); }
    [Export("ovidRedo:")] private void RedoKey(UIKeyCommand _) { if (_text.UndoManager?.CanRedo == true) _text.UndoManager.Redo(); }

    // ───────────────────────────── demo page for screenshots ─────────────────────────────

    private void ShowDemo(FontChoice font)
    {
        var doc = new OvidDocument { Font = font };
        doc.Append("Metamorphoses\n\n", bold: true);
        doc.Append("In nova fert animus mutatas dicere formas corpora. ", italic: true);
        doc.Append("My mind is bent to tell of bodies changed into new forms.\n\n");
        doc.Append("Nothing on the screen but the words. Make them ");
        doc.Append("bold", bold: true);
        doc.Append(", ");
        doc.Append("italic", italic: true);
        doc.Append(" or ");
        doc.Append("underlined", underline: true);
        doc.Append(", and keep going.");
        ShowDocument(doc);
        _dirty = false;
        UpdateStatus();
    }
}

/// <summary>The Open sheet: every document in Ovid's folder, newest first, plus a way in from the Files app.</summary>
internal sealed class DocumentListController : UITableViewController
{
    private readonly DocumentLibrary _library;
    private readonly Action<string> _open;
    private readonly Action _import;
    private IReadOnlyList<LibraryEntry> _entries = Array.Empty<LibraryEntry>();

    public DocumentListController(DocumentLibrary library, Action<string> open, Action import) : base(UITableViewStyle.Plain)
    {
        _library = library;
        _open = open;
        _import = import;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Title = "Open";
        TableView.BackgroundColor = Theme.Background;
        TableView.SeparatorColor = Theme.Border;
        TableView.RegisterClassForCellReuse(typeof(UITableViewCell), "doc");

        var appearance = new UINavigationBarAppearance();
        appearance.ConfigureWithOpaqueBackground();
        appearance.BackgroundColor = Theme.Background;
        appearance.ShadowColor = Theme.Border;
        appearance.TitleTextAttributes = new UIStringAttributes { ForegroundColor = Theme.Green, Font = Theme.Font(FontChoice.Typewriter, 18), Shadow = Theme.Glow() };
        NavigationItem.StandardAppearance = appearance;
        NavigationItem.ScrollEdgeAppearance = appearance;

        NavigationItem.LeftBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Cancel, (_, _) => DismissViewController(true, null));
        NavigationItem.RightBarButtonItem = new UIBarButtonItem("From Files…", UIBarButtonItemStyle.Plain, (_, _) => DismissViewController(true, _import));
        _entries = _library.List();
    }

    public override nint RowsInSection(UITableView tableView, nint section) => Math.Max(1, _entries.Count);

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("doc", indexPath);
        cell.BackgroundColor = Theme.Background;
        cell.SelectedBackgroundView = new UIView { BackgroundColor = Theme.Selection };
        var c = UIListContentConfiguration.SubtitleCellConfiguration;
        if (_entries.Count == 0)
        {
            c.Text = "Nothing saved yet.";
            c.TextProperties.Color = Theme.DimGreen;
            cell.SelectionStyle = UITableViewCellSelectionStyle.None;
        }
        else
        {
            var e = _entries[indexPath.Row];
            c.Text = e.Name;
            c.TextProperties.Color = Theme.Green;
            c.SecondaryText = e.Modified.ToString("ddd d MMM yyyy, h:mm tt");
            c.SecondaryTextProperties.Color = Theme.DimGreen;
            cell.SelectionStyle = UITableViewCellSelectionStyle.Default;
        }
        c.TextProperties.Font = Theme.Font(FontChoice.Typewriter, 17);
        c.SecondaryTextProperties.Font = Theme.Font(FontChoice.Typewriter, 12);
        cell.ContentConfiguration = c;
        return cell;
    }

    public override string TitleForFooter(UITableView tableView, nint section)
        => "Saved in the Files app under On My iPhone › Ovid.";

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
    {
        if (_entries.Count == 0) { tableView.DeselectRow(indexPath, true); return; }
        var path = _entries[indexPath.Row].Path;
        DismissViewController(true, () => _open(path));
    }
}
