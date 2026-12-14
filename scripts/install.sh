#!/usr/bin/env bash
# Installs Ovid for the current user: ~/.local/bin/ovid plus an entry in the applications menu.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
src="$here/ovid"
[[ -x "$src" ]] || src="$here/../dist/ovid-linux-x64/ovid"
[[ -x "$src" ]] || { echo "Can't find the ovid executable next to this script. Run scripts/build.sh first."; exit 1; }

mkdir -p "$HOME/.local/bin" "$HOME/.local/share/applications" "$HOME/.local/share/ovid"
install -m 755 "$src" "$HOME/.local/bin/ovid"
icon="$(dirname "$src")/ovid.png"
[[ -f "$icon" ]] || icon="$here/../packaging/icons/256x256/ovid.png"
[[ -f "$icon" ]] && install -Dm644 "$icon" "$HOME/.local/share/icons/hicolor/256x256/apps/ovid.png"
[[ -d "$(dirname "$src")/Fonts" ]] && cp "$(dirname "$src")"/Fonts/*.txt "$HOME/.local/share/ovid/" 2>/dev/null || true

cat > "$HOME/.local/share/applications/ovid.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Ovid
Comment=Distraction-free writing, green screen style
Exec=$HOME/.local/bin/ovid
Icon=ovid
Terminal=false
Categories=Office;WordProcessor;
DESKTOP

echo "Installed Ovid to ~/.local/bin/ovid and added it to your applications menu."
echo "Start it from the menu or by typing: ovid"
