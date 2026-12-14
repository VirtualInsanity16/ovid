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

**Debian, Ubuntu, Linux Mint, Pop!_OS and friends:** download `ovid_<version>_amd64.deb` and run

```sh
sudo apt install ./ovid_1.0.0_amd64.deb
```

Ovid then shows up in your applications menu, and `ovid` starts it from a terminal.
Remove it with `sudo apt remove ovid` (your documents stay where they are).

**Other distributions:** unpack `ovid-linux-x64.tar.gz` and run `./ovid`, or `./install.sh` to add
it to your applications menu.

Either way the program is self-contained (no .NET needed). It uses GTK 3, which every mainstream
Linux desktop already has.

## Build from source

Needs the [.NET 10 SDK](https://learn.microsoft.com/dotnet/core/install/linux).

```sh
scripts/build-deb.sh        # runs the tests, then builds dist/ovid_<version>_amd64.deb (add arm64 for ARM)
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
packaging/        .desktop entry and the broken-column icon (SVG + PNG sizes) for the .deb
scripts/          build-deb.sh, build.sh and install.sh
```

## Fonts

Courier Prime, VT323 and Liberation Serif are bundled under the SIL Open Font License; the
license texts are in `src/Ovid/Fonts/`.
