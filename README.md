# Ovid

A distraction-free writing program for Linux. It fills the whole screen with an old green-phosphor
terminal look: glowing green text, faint scanlines and a blinking block cursor. There is nothing
else on screen but a slim toolbar, which fades while you type.

![Ovid](docs/screenshot.png)

## Using it

| Key | What it does |
| --- | --- |
| **Ctrl+Q** | Quit (the only way out; unsaved writing is saved first) |
| Ctrl+S | Save (asks for a name the first time) |
| Ctrl+O | Open a document |
| Ctrl+N | New document (your current one is saved first) |
| Ctrl+B / Ctrl+I / Ctrl+U | Bold / italic / underline |
| Ctrl+Z, Ctrl+Y (or Ctrl+Shift+Z) | Undo, redo |

The toolbar has, from left to right:

- **Open** (folder icon), **Save** (floppy disk icon) and **New** (blank page icon). New saves
  what you're working on first, then gives you an empty page.
- **Fonts**: Times (Times New Roman, or the look-alike Liberation Serif if it isn't installed),
  Typewriter (Courier Prime) and Terminal (VT323). The font applies to the whole document.
- **B**, **I**, **U**: bold, italic, underline. With text selected they change the selection;
  otherwise they change what you type next.
- On the right: the document name, word count, save status, and the **save folder**. Click the
  folder to choose a different one.

### Where your writing goes

- Documents are saved as **RTF** files in `~/Documents/Ovid` unless you choose another folder.
  RTF opens in LibreOffice Writer, Word, and most other word processors.
- Ovid **autosaves every 5 minutes**. A new document that hasn't been named yet is saved as
  `Untitled <date> <time>.rtf`; the next Ctrl+S lets you rename it.
- Settings (save folder, last font) live in `~/.config/ovid/settings.json`.

## Install

Download or build `ovid-linux-x64.tar.gz`, unpack it, and run `./install.sh`. That copies `ovid`
to `~/.local/bin` and adds Ovid to your applications menu. You can also just run `./ovid` directly.

The executable is self-contained (no .NET needed). It uses GTK 3, which every mainstream Linux
desktop already has (`libgtk-3-0` on Debian/Ubuntu, `gtk3` on Fedora and Arch).

## Build from source

Needs the [.NET 10 SDK](https://learn.microsoft.com/dotnet/core/install/linux).

```sh
scripts/build.sh            # runs the tests, then builds dist/ovid-linux-x64/ovid and a .tar.gz
dotnet run --project src/Ovid   # run straight from source
```

## Tests

- `dotnet test tests/Ovid.Tests`: unit tests for RTF reading and writing, the save folder,
  settings and undo.
- `tests/ui-smoke.sh [path-to-ovid]`: drives the real window in a virtual display (needs
  `xvfb`, `xdotool`, `imagemagick`). It types formatted text, saves, autosaves, switches font,
  quits with Ctrl+Q, reopens and checks the files on disk.

## Project layout

```
src/Ovid.Core     Document model, RTF reader/writer, settings, file handling, undo (no GUI)
src/Ovid          The GTK app: window, toolbar, green theme, block cursor, glow
tests/            Unit tests and the UI smoke test
scripts/          build.sh and install.sh
```

## Fonts

Courier Prime, VT323 and Liberation Serif are bundled under the SIL Open Font License; the
license texts are in `src/Ovid/Fonts/`.
