using Gtk;
using Ovid.Core;

namespace Ovid;

/// <summary>The green-phosphor look, done with GTK CSS.</summary>
internal static class Theme
{
    public const double R = 0x33 / 255.0, G = 0xff / 255.0, B = 0x66 / 255.0;
    private static CssProvider? _fontProvider;

    private const string Css = @"
* { outline-width: 0; }
window, .ovid-root, scrolledwindow, viewport { background-color: #030703; }

textview, textview text {
  background-color: #030703;
  color: #33ff66;
  caret-color: transparent;            /* Ovid draws its own blinking block cursor */
}
textview text selection {
  background-color: #145a28;
  color: #b6ffc9;
}

.toolbar {
  background-color: #030703;
  border-bottom: 1px solid #0c3317;
  padding: 6px 18px;
  transition: opacity 400ms ease-out;
}
.toolbar.dim { opacity: 0.25; }

.toolbar button, popover button, dialog button {
  background-image: none;
  background-color: transparent;
  border: 1px solid transparent;
  border-radius: 2px;
  box-shadow: none;
  color: #33ff66;
  text-shadow: 0 0 6px rgba(51, 255, 102, 0.7);
  padding: 2px 10px;
  min-height: 0;
  -gtk-icon-shadow: none;
}
.toolbar button:hover, popover button:hover { border-color: #1f8a3e; }
.toolbar button.active {
  background-color: #33ff66;
  color: #030703;
  text-shadow: none;
}
.toolbar label, popover label { color: #33ff66; }
.toolbar button.active label { color: #030703; text-shadow: none; }
.toolbar .status, popover .dim-text { color: #1c9440; text-shadow: none; }
.toolbar .separator-text { color: #0f5a26; }

.font-times { font-family: 'Times New Roman', 'Liberation Serif', serif; font-size: 13pt; }
.font-typewriter { font-family: 'Courier Prime', monospace; font-size: 12pt; }
.font-terminal { font-family: 'VT323', monospace; font-size: 16pt; }
.fmt-bold { font-weight: bold; }
.fmt-italic { font-style: italic; }
.fmt-underline { text-decoration-line: underline; }

popover, popover.background {
  background-color: #030703;
  border: 1px solid #1f8a3e;
  border-radius: 2px;
  box-shadow: 0 0 14px rgba(51, 255, 102, 0.25);
  color: #33ff66;
}
popover list, popover row { background-color: #030703; color: #33ff66; }
popover row:hover, popover row:selected { background-color: #0f3d1c; }
entry {
  background-color: #000;
  background-image: none;
  color: #33ff66;
  caret-color: #33ff66;
  border: 1px solid #1f8a3e;
  border-radius: 2px;
  box-shadow: none;
  font-family: 'Courier Prime', monospace;
}
entry selection { background-color: #145a28; color: #b6ffc9; }
popover label, .toolbar .status { font-family: 'Courier Prime', monospace; font-size: 11pt; }
scrollbar, scrollbar trough { background-color: transparent; border: none; }
scrollbar slider { background-color: #0f5a26; border: none; min-width: 4px; }
";

    public static void Apply()
    {
        var settings = Settings.Default;
        settings.ThemeName = "Adwaita";
        settings.ApplicationPreferDarkTheme = true;

        var provider = new CssProvider();
        provider.LoadFromData(Css);
        StyleContext.AddProviderForScreen(Gdk.Screen.Default, provider, StyleProviderPriority.Application);
    }

    /// <summary>Sets the page font. Applies to the whole document.</summary>
    public static void SetEditorFont(FontChoice font)
    {
        var families = string.Join(", ", FontChoices.PangoFamily(font).Split(',').Select(f => f == "serif" || f == "monospace" ? f : $"'{f}'"));
        var css = $"textview, textview text {{ font-family: {families}; font-size: {FontChoices.ScreenPoints(font)}pt; }}";
        if (_fontProvider == null)
        {
            _fontProvider = new CssProvider();
            StyleContext.AddProviderForScreen(Gdk.Screen.Default, _fontProvider, StyleProviderPriority.Application + 1);
        }
        _fontProvider.LoadFromData(css);
    }
}
