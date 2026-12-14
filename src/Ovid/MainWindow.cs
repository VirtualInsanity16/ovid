using Gtk;
using Ovid.Core;

namespace Ovid;

/// <summary>The one and only Ovid window: full screen, a slim toolbar, and the page.</summary>
internal sealed class MainWindow : Window
{
    private readonly SettingsStore _settingsStore = new();
    private readonly OvidSettings _settings;
    private DocumentLibrary _library;

    private readonly TextBuffer _buffer;
    private readonly OvidTextView _view;
    private readonly TextTag _boldTag, _italicTag, _underlineTag;

    private readonly Box _toolbar;
    private readonly Button _openButton, _saveButton, _newButton, _boldButton, _italicButton, _underlineButton, _folderButton;
    private readonly Dictionary<FontChoice, Button> _fontButtons = new();
    private readonly Label _status;

    private readonly UndoHistory<EditorSnapshot> _undo = new();

    private FontChoice _font;
    private string? _currentPath;
    private bool _dirty;
    private bool _autoNamed;        // the file name was picked by autosave; offer to rename on the next Ctrl+S
    private bool _loading;          // true while we fill the buffer ourselves (load, undo)
    private bool _quitting;
    private bool _typingBold, _typingItalic, _typingUnderline;
    private DateTime? _lastSaved;
    private string _lastSaveKind = "Saved";
    private uint _statusTimer;

    public MainWindow() : base(WindowType.Toplevel)
    {
        _settings = _settingsStore.Load();
        _library = new DocumentLibrary(_settings.SaveDirectory);
        _font = _settings.Font;

        Title = "Ovid";
        IconName = "ovid";
        Decorated = false;
        AddEvents((int)(Gdk.EventMask.PointerMotionMask | Gdk.EventMask.KeyPressMask));
        StyleContext.AddClass("ovid-root");

        // Fill the screen even before the window manager applies full screen (or if there is none).
        var monitor = Display.GetMonitorAtPoint(0, 0) ?? Display.PrimaryMonitor;
        if (monitor != null)
        {
            var g = monitor.Geometry;
            SetDefaultSize(g.Width, g.Height);
            Move(g.X, g.Y);
        }
        Fullscreen();

        // ----- the page -----
        _buffer = new TextBuffer(new TextTagTable());
        _boldTag = new TextTag("bold") { Weight = Pango.Weight.Bold };
        _italicTag = new TextTag("italic") { Style = Pango.Style.Italic };
        _underlineTag = new TextTag("underline") { Underline = Pango.Underline.Single };
        _buffer.TagTable.Add(_boldTag);
        _buffer.TagTable.Add(_italicTag);
        _buffer.TagTable.Add(_underlineTag);
        _buffer.InsertText += OnBeforeInsert;
        _buffer.InsertText += OnAfterInsert;
        _buffer.DeleteRange += OnBeforeDelete;
        _buffer.Changed += OnBufferChanged;
        _buffer.MarkSet += OnMarkSet;

        _view = new OvidTextView(_buffer);
        _view.KeyPressEvent += OnViewKeyPress;

        var scroller = new ScrolledWindow { HscrollbarPolicy = PolicyType.Never, VscrollbarPolicy = PolicyType.Automatic };
        scroller.Add(_view);

        // ----- the toolbar -----
        _toolbar = new Box(Orientation.Horizontal, 4);
        _toolbar.StyleContext.AddClass("toolbar");

        _openButton = IconButton(Icons.Open(), "Open a document (Ctrl+O)", (_, _) => ShowOpenList());
        _saveButton = IconButton(Icons.Save(), "Save (Ctrl+S)", (_, _) => SaveRequested());
        _toolbar.PackStart(_openButton, false, false, 0);
        _newButton = IconButton(Icons.New(), "New document (Ctrl+N)", (_, _) => NewDocument());
        _toolbar.PackStart(_saveButton, false, false, 0);
        _toolbar.PackStart(_newButton, false, false, 0);
        _toolbar.PackStart(Separator(), false, false, 6);

        foreach (var f in FontChoices.All)
        {
            var fb = TextButton(FontChoices.Label(f), $"Use the {FontChoices.RtfName(f)} font", (_, _) => SetFont(f, userAction: true));
            fb.StyleContext.AddClass(f switch
            {
                FontChoice.TimesNewRoman => "font-times",
                FontChoice.Typewriter => "font-typewriter",
                _ => "font-terminal",
            });
            _fontButtons[f] = fb;
            _toolbar.PackStart(fb, false, false, 0);
        }
        _toolbar.PackStart(Separator(), false, false, 6);

        _boldButton = TextButton("B", "Bold (Ctrl+B)", (_, _) => ToggleFormat(_boldTag));
        _italicButton = TextButton("I", "Italic (Ctrl+I)", (_, _) => ToggleFormat(_italicTag));
        _underlineButton = TextButton("U", "Underline (Ctrl+U)", (_, _) => ToggleFormat(_underlineTag));
        _boldButton.StyleContext.AddClass("fmt-bold");
        _italicButton.StyleContext.AddClass("fmt-italic");
        _underlineButton.StyleContext.AddClass("fmt-underline");
        _toolbar.PackStart(_boldButton, false, false, 0);
        _toolbar.PackStart(_italicButton, false, false, 0);
        _toolbar.PackStart(_underlineButton, false, false, 0);

        _folderButton = TextButton("", "Choose the folder where Ovid saves", (_, _) => ChooseFolder());
        _toolbar.PackEnd(_folderButton, false, false, 0);
        _status = new Label("") { Xalign = 1 };
        _status.StyleContext.AddClass("status");
        _toolbar.PackEnd(_status, false, false, 12);

        var root = new Box(Orientation.Vertical, 0);
        root.PackStart(_toolbar, false, false, 0);
        root.PackStart(scroller, true, true, 0);
        Add(root);

        // ----- window behaviour -----
        KeyPressEvent += OnWindowKeyPress;
        MotionNotifyEvent += (_, _) => _toolbar.StyleContext.RemoveClass("dim");
        DeleteEvent += (_, a) => a.RetVal = !_quitting;       // only Ctrl+Q closes Ovid
        WindowStateEvent += (_, a) =>
        {
            bool lostFullscreen = (a.Event.ChangedMask & Gdk.WindowState.Fullscreen) != 0
                                  && (a.Event.NewWindowState & Gdk.WindowState.Fullscreen) == 0;
            if (lostFullscreen && !_quitting) GLib.Idle.Add(() => { Fullscreen(); return false; });
        };
        Shown += (_, _) => _view.GrabFocus();

        // Autosave. OVID_AUTOSAVE_SECONDS exists only so the automated test can run quickly.
        uint autosaveMs = (uint)_settings.AutosaveMinutes * 60_000;
        if (uint.TryParse(Environment.GetEnvironmentVariable("OVID_AUTOSAVE_SECONDS"), out var testSecs) && testSecs > 0)
            autosaveMs = testSecs * 1000;
        GLib.Timeout.Add(autosaveMs, () => { Autosave(); return true; });

        SetFont(_font, userAction: false);
        UpdateFolderButton();
        UpdateFormatButtons();
        UpdateStatus();
    }

    // =====================================================================================
    // Toolbar helpers

    private static Button IconButton(Widget icon, string tip, EventHandler onClick)
    {
        var b = new Button { Child = icon, TooltipText = tip, FocusOnClick = false, Relief = ReliefStyle.None };
        b.Clicked += onClick;
        return b;
    }

    private static Button TextButton(string text, string tip, EventHandler onClick)
    {
        var b = new Button(text) { TooltipText = tip, FocusOnClick = false, Relief = ReliefStyle.None };
        b.Clicked += onClick;
        return b;
    }

    private static Label Separator()
    {
        var l = new Label("│");
        l.StyleContext.AddClass("separator-text");
        return l;
    }

    private static void SetActive(Widget w, bool active)
    {
        if (active) w.StyleContext.AddClass("active");
        else w.StyleContext.RemoveClass("active");
    }

    // =====================================================================================
    // Keyboard

    [GLib.ConnectBefore]
    private void OnWindowKeyPress(object o, KeyPressEventArgs args)
    {
        var e = args.Event;
        bool ctrl = (e.State & Gdk.ModifierType.ControlMask) != 0;
        bool shift = (e.State & Gdk.ModifierType.ShiftMask) != 0;
        if (!ctrl) return;
        switch ((Gdk.Key)Gdk.Keyval.ToLower((uint)e.Key))
        {
            case Gdk.Key.q: Quit(); break;
            case Gdk.Key.s: SaveRequested(); break;
            case Gdk.Key.o: ShowOpenList(); break;
            case Gdk.Key.n: NewDocument(); break;
            case Gdk.Key.b: ToggleFormat(_boldTag); break;
            case Gdk.Key.i: ToggleFormat(_italicTag); break;
            case Gdk.Key.u: ToggleFormat(_underlineTag); break;
            case Gdk.Key.z: if (shift) Redo(); else Undo(); break;
            case Gdk.Key.y: Redo(); break;
            default: return;
        }
        args.RetVal = true;
    }

    [GLib.ConnectBefore]
    private void OnViewKeyPress(object o, KeyPressEventArgs args)
    {
        // Typing fades the toolbar; moving the mouse brings it back.
        if ((args.Event.State & Gdk.ModifierType.ControlMask) == 0)
            _toolbar.StyleContext.AddClass("dim");
    }

    // =====================================================================================
    // Typing, formatting and undo

    [GLib.ConnectBefore]
    private void OnBeforeInsert(object o, InsertTextArgs args)
    {
        if (_loading) return;
        _undo.BeforeEdit(UndoHistory<EditorSnapshot>.EditKind.Insert, DateTime.UtcNow, Capture);
    }

    private void OnAfterInsert(object o, InsertTextArgs args)
    {
        if (_loading) return;
        // Give new text the current typing style (GTK does not carry tags over on its own).
        int chars = args.NewText.EnumerateRunes().Count();
        var end = args.Pos;
        var start = _buffer.GetIterAtOffset(end.Offset - chars);
        ApplyStyle(start, end, _typingBold, _typingItalic, _typingUnderline);
    }

    [GLib.ConnectBefore]
    private void OnBeforeDelete(object o, DeleteRangeArgs args)
    {
        if (_loading) return;
        _undo.BeforeEdit(UndoHistory<EditorSnapshot>.EditKind.Delete, DateTime.UtcNow, Capture);
    }

    private void OnBufferChanged(object? o, EventArgs e)
    {
        if (_loading) return;
        _dirty = true;
        ScheduleStatusUpdate();
    }

    private void OnMarkSet(object o, MarkSetArgs args)
    {
        if (_loading || args.Mark != _buffer.InsertMark) return;
        _undo.Break();
        // The typing style follows the character just before the cursor.
        var it = _buffer.GetIterAtMark(_buffer.InsertMark);
        if (it.Offset > 0)
        {
            var before = it;
            before.BackwardChar();
            _typingBold = before.HasTag(_boldTag);
            _typingItalic = before.HasTag(_italicTag);
            _typingUnderline = before.HasTag(_underlineTag);
        }
        else
        {
            _typingBold = _typingItalic = _typingUnderline = false;
        }
        UpdateFormatButtons();
    }

    private void ApplyStyle(TextIter start, TextIter end, bool bold, bool italic, bool underline)
    {
        Set(_boldTag, bold);
        Set(_italicTag, italic);
        Set(_underlineTag, underline);

        void Set(TextTag tag, bool on)
        {
            if (on) _buffer.ApplyTag(tag, start, end);
            else _buffer.RemoveTag(tag, start, end);
        }
    }

    /// <summary>
    /// With text selected: turns the format on for all of it, or off if it is already on everywhere.
    /// With no selection: switches the format for what you type next.
    /// </summary>
    private void ToggleFormat(TextTag tag)
    {
        if (_buffer.GetSelectionBounds(out var start, out var end))
        {
            _undo.BeforeEdit(UndoHistory<EditorSnapshot>.EditKind.Format, DateTime.UtcNow, Capture);
            bool allOn = start.HasTag(tag);
            if (allOn)
            {
                var probe = start;
                if (probe.ForwardToTagToggle(tag) && probe.Compare(end) < 0) allOn = false;
            }
            if (allOn) _buffer.RemoveTag(tag, start, end);
            else _buffer.ApplyTag(tag, start, end);
            SetTyping(tag, !allOn);
            _dirty = true;
            ScheduleStatusUpdate();
        }
        else
        {
            SetTyping(tag, !GetTyping(tag));
        }
        UpdateFormatButtons();
        _view.GrabFocus();
    }

    private bool GetTyping(TextTag tag) => tag == _boldTag ? _typingBold : tag == _italicTag ? _typingItalic : _typingUnderline;

    private void SetTyping(TextTag tag, bool on)
    {
        if (tag == _boldTag) _typingBold = on;
        else if (tag == _italicTag) _typingItalic = on;
        else _typingUnderline = on;
    }

    private void UpdateFormatButtons()
    {
        SetActive(_boldButton, _typingBold);
        SetActive(_italicButton, _typingItalic);
        SetActive(_underlineButton, _typingUnderline);
    }

    private EditorSnapshot Capture() => new(ToDocument(), _buffer.GetIterAtMark(_buffer.InsertMark).Offset);

    private void Restore(EditorSnapshot snap)
    {
        LoadIntoBuffer(snap.Document);
        _buffer.PlaceCursor(_buffer.GetIterAtOffset(Math.Min(snap.CursorOffset, _buffer.CharCount)));
        _view.ScrollToMark(_buffer.InsertMark, 0.1, false, 0, 0);
        if (snap.Document.Font != _font) SetFont(snap.Document.Font, userAction: false);
        _dirty = true;
        ScheduleStatusUpdate();
    }

    private void Undo()
    {
        if (_undo.TryUndo(Capture(), out var prev)) Restore(prev);
    }

    private void Redo()
    {
        if (_undo.TryRedo(Capture(), out var next)) Restore(next);
    }

    // =====================================================================================
    // Fonts

    private void SetFont(FontChoice font, bool userAction)
    {
        if (userAction && font != _font)
        {
            _undo.BeforeEdit(UndoHistory<EditorSnapshot>.EditKind.Format, DateTime.UtcNow, Capture);
            _dirty = true;
            _settings.Font = font;          // new documents start in the last font you picked
            TrySaveSettings();
        }
        _font = font;
        Theme.SetEditorFont(font);
        foreach (var (f, b) in _fontButtons) SetActive(b, f == font);
        _view.WakeCursor();
        _view.GrabFocus();
        ScheduleStatusUpdate();
    }

    // =====================================================================================
    // Buffer <-> document

    private OvidDocument ToDocument()
    {
        var doc = new OvidDocument { Font = _font };
        var it = _buffer.StartIter;
        while (!it.IsEnd)
        {
            var next = it;
            if (!next.ForwardToTagToggle(null!)) next = _buffer.EndIter;
            doc.Append(_buffer.GetText(it, next, true), it.HasTag(_boldTag), it.HasTag(_italicTag), it.HasTag(_underlineTag));
            it = next;
        }
        return doc;
    }

    private void LoadIntoBuffer(OvidDocument doc)
    {
        _loading = true;
        try
        {
            _buffer.Text = "";
            foreach (var run in doc.Runs)
            {
                var end = _buffer.EndIter;
                int startOffset = end.Offset;
                _buffer.Insert(ref end, run.Text);
                ApplyStyle(_buffer.GetIterAtOffset(startOffset), _buffer.EndIter, run.Bold, run.Italic, run.Underline);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    // =====================================================================================
    // Saving and opening

    private bool HasText => _buffer.Text.Any(c => !char.IsWhiteSpace(c));

    private void SaveRequested()
    {
        if (_currentPath != null && !_autoNamed)
        {
            SaveTo(_currentPath, "Saved");
            return;
        }
        // First save (or first save after autosave picked a name): ask for a name under the save icon.
        var pop = new Popover(_saveButton) { Modal = true, Position = PositionType.Bottom };
        var box = new Box(Orientation.Vertical, 6) { BorderWidth = 12 };
        box.PackStart(new Label("Name this document:") { Xalign = 0 }, false, false, 0);
        var suggested = _currentPath != null ? System.IO.Path.GetFileNameWithoutExtension(_currentPath) : DocumentLibrary.DefaultTitle(DateTime.Now);
        var entry = new Entry { Text = suggested, WidthChars = 36, ActivatesDefault = false };
        box.PackStart(entry, false, false, 0);
        var hint = new Label($"Saves to {Tilde(_library.Directory)}   ·   Enter to save, Esc to cancel") { Xalign = 0 };
        hint.StyleContext.AddClass("dim-text");
        box.PackStart(hint, false, false, 0);
        pop.Add(box);
        entry.Activated += (_, _) =>
        {
            var title = entry.Text;          // read before closing: closing the pop-up destroys the entry
            pop.Popdown();
            var autoPath = _autoNamed ? _currentPath : null;
            bool sameName = autoPath != null
                && DocumentLibrary.ToFileName(title) == System.IO.Path.GetFileName(autoPath)
                && System.IO.Path.GetDirectoryName(autoPath) == _library.Directory;
            var path = sameName ? autoPath! : _library.UniquePathFor(title);
            if (SaveTo(path, "Saved"))
            {
                _autoNamed = false;
                // The autosaved copy now lives under its real name.
                if (autoPath != null && autoPath != path)
                    try { File.Delete(autoPath); } catch (IOException) { }
            }
        };
        // Destroy on the next idle tick, not inside the Closed signal itself (avoids a GTK toggle-ref warning).
        pop.Closed += (_, _) => { _view.GrabFocus(); GLib.Idle.Add(() => { pop.Destroy(); return false; }); };
        pop.ShowAll();
        pop.Popup();
        entry.GrabFocus();
        entry.SelectRegion(0, -1);
    }

    private bool SaveTo(string path, string kind)
    {
        try
        {
            DocumentLibrary.Save(ToDocument(), path);
            _currentPath = path;
            _dirty = false;
            _lastSaved = DateTime.Now;
            _lastSaveKind = kind;
            UpdateStatus();
            return true;
        }
        catch (Exception e)
        {
            ShowError($"Could not save to {Tilde(path)}:\n{e.Message}");
            return false;
        }
    }

    /// <summary>Saves quietly if there is unsaved writing, naming new documents automatically.</summary>
    private bool SaveIfNeeded(string kind)
    {
        if (!_dirty || !HasText) return true;
        if (_currentPath == null)
        {
            if (!SaveTo(_library.UniquePathFor(DocumentLibrary.DefaultTitle(DateTime.Now)), kind)) return false;
            _autoNamed = true;
            return true;
        }
        return SaveTo(_currentPath, kind);
    }

    private void Autosave() => SaveIfNeeded("Autosaved");

    private void ShowOpenList()
    {
        var pop = new Popover(_openButton) { Modal = true, Position = PositionType.Bottom };
        var outer = new Box(Orientation.Vertical, 6) { BorderWidth = 10 };
        var heading = new Label($"Documents in {Tilde(_library.Directory)}") { Xalign = 0 };
        heading.StyleContext.AddClass("dim-text");
        outer.PackStart(heading, false, false, 0);

        var list = new ListBox { SelectionMode = SelectionMode.Browse, ActivateOnSingleClick = true };
        var paths = new List<string?>();

        list.Add(ListRow("+ New document", ""));
        paths.Add(null);
        foreach (var entry in _library.List())
        {
            list.Add(ListRow(entry.Name, entry.Modified.ToString("MMM d, h:mm tt")));
            paths.Add(entry.Path);
        }

        list.ListRowActivated += (_, a) =>
        {
            var path = paths[a.Row.Index];
            pop.Popdown();
            if (path == null) NewDocument();
            else OpenDocument(path);
        };

        var scroll = new ScrolledWindow { HscrollbarPolicy = PolicyType.Never, PropagateNaturalHeight = true, MaxContentHeight = 480 };
        scroll.SetSizeRequest(520, -1);
        scroll.Add(list);
        outer.PackStart(scroll, true, true, 0);
        pop.Add(outer);
        // Destroy on the next idle tick, not inside the Closed signal itself (avoids a GTK toggle-ref warning).
        pop.Closed += (_, _) => { _view.GrabFocus(); GLib.Idle.Add(() => { pop.Destroy(); return false; }); };
        pop.ShowAll();
        pop.Popup();
        list.SelectRow(list.GetRowAtIndex(paths.Count > 1 ? 1 : 0));
        list.GetRowAtIndex(paths.Count > 1 ? 1 : 0)?.GrabFocus();
    }

    private static Widget ListRow(string name, string when)
    {
        var box = new Box(Orientation.Horizontal, 16) { BorderWidth = 6 };
        box.PackStart(new Label(name) { Xalign = 0, Ellipsize = Pango.EllipsizeMode.End, MaxWidthChars = 44 }, true, true, 0);
        var w = new Label(when);
        w.StyleContext.AddClass("dim-text");
        box.PackEnd(w, false, false, 0);
        return box;
    }

    private void NewDocument()
    {
        if (!SaveIfNeeded("Saved")) return;
        LoadIntoBuffer(new OvidDocument { Font = _settings.Font });
        SetFont(_settings.Font, userAction: false);
        ResetForDocument(null);
    }

    private void OpenDocument(string path)
    {
        if (path == _currentPath) return;
        if (!SaveIfNeeded("Saved")) return;
        OvidDocument doc;
        try
        {
            doc = DocumentLibrary.Load(path, _settings.Font);
        }
        catch (Exception e)
        {
            ShowError($"Could not open {Tilde(path)}:\n{e.Message}");
            return;
        }
        LoadIntoBuffer(doc);
        SetFont(doc.Font, userAction: false);
        // Keep editing a .txt file as RTF alongside it rather than overwriting it.
        var target = path.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase) ? path : _library.UniquePathFor(System.IO.Path.GetFileNameWithoutExtension(path));
        ResetForDocument(target);
        if (target != path) _dirty = true;
    }

    private void ResetForDocument(string? path)
    {
        _currentPath = path;
        _autoNamed = false;
        _dirty = false;
        _lastSaved = null;
        _undo.Clear();
        _buffer.PlaceCursor(_buffer.EndIter);
        _view.ScrollToMark(_buffer.InsertMark, 0.1, false, 0, 0);
        UpdateStatus();
        _view.GrabFocus();
    }

    private void ChooseFolder()
    {
        using var dialog = new FileChooserDialog("Choose where Ovid saves your writing", this, FileChooserAction.SelectFolder,
            "Cancel", ResponseType.Cancel, "Use this folder", ResponseType.Accept);
        dialog.CreateFolders = true;
        Directory.CreateDirectory(_library.Directory);
        dialog.SetCurrentFolder(_library.Directory);
        if (dialog.Run() == (int)ResponseType.Accept && !string.IsNullOrEmpty(dialog.Filename))
        {
            _settings.SaveDirectory = dialog.Filename;
            _library = new DocumentLibrary(dialog.Filename);
            TrySaveSettings();
            UpdateFolderButton();
        }
        dialog.Destroy();
        _view.GrabFocus();
    }

    private void TrySaveSettings()
    {
        try { _settingsStore.Save(_settings); }
        catch (Exception e) { Console.Error.WriteLine($"ovid: could not save settings: {e.Message}"); }
    }

    private void Quit()
    {
        if (!SaveIfNeeded("Saved")) return;   // never lose writing: stay open if the save failed
        _quitting = true;
        Hide();                               // disappear at once; GTK and .NET take a moment to shut down
        Application.Quit();
    }

    private void ShowError(string message)
    {
        using var md = new MessageDialog(this, DialogFlags.Modal, MessageType.Error, ButtonsType.Ok, false, "{0}", message);
        md.Run();
        md.Destroy();
    }

    // =====================================================================================
    // Status

    private void ScheduleStatusUpdate()
    {
        if (_statusTimer != 0) return;
        _statusTimer = GLib.Timeout.Add(300, () => { _statusTimer = 0; UpdateStatus(); return false; });
    }

    private void UpdateStatus()
    {
        string name = _currentPath != null ? System.IO.Path.GetFileNameWithoutExtension(_currentPath) : "Untitled";
        int words = _buffer.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        string state = _dirty ? "unsaved"
            : _lastSaved is DateTime t ? $"{_lastSaveKind} {t:h:mm tt}"
            : _currentPath != null ? "opened" : "";
        _status.Text = string.Join("   ·   ", new[] { name, $"{words:N0} words", state }.Where(s => s.Length > 0));
    }

    private void UpdateFolderButton()
    {
        _folderButton.Label = Tilde(_library.Directory);
        foreach (var child in _folderButton.Children) if (child is Label l) l.StyleContext.AddClass("status");
    }

    private static string Tilde(string path)
    {
        var home = OvidSettings.Home;
        return path.StartsWith(home, StringComparison.Ordinal) ? "~" + path[home.Length..] : path;
    }
}
