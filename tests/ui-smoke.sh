#!/usr/bin/env bash
# End-to-end check of the real Ovid window in a virtual X display.
# Needs: xvfb, xdotool, imagemagick (for screenshots). Usage: tests/ui-smoke.sh [path-to-ovid]
set -euo pipefail

APP="${1:-$(dirname "$0")/../src/Ovid/bin/Debug/net10.0/linux-x64/ovid}"
OUT="${OUT:-/tmp/ovid-ui-smoke}"
DISP=:97
rm -rf "$OUT"; mkdir -p "$OUT/home"
export HOME="$OUT/home" XDG_CONFIG_HOME="$OUT/home/.config" XDG_CACHE_HOME="$OUT/home/.cache"
export OVID_AUTOSAVE_SECONDS=3 DISPLAY=$DISP
export OVID_DEBUG_GC=1   # constant garbage collection, to catch GTK# object-lifetime warnings
DOCS="$HOME/Documents/Ovid"
fail() { echo "FAIL: $*"; exit 1; }
pass() { echo "ok - $*"; }

Xvfb $DISP -screen 0 1600x900x24 >"$OUT/xvfb.log" 2>&1 & XPID=$!
trap 'kill $XPID 2>/dev/null || true; [[ -n "${APID:-}" ]] && kill $APID 2>/dev/null || true' EXIT
sleep 1

start_app() { "$APP" >>"$OUT/app.log" 2>&1 & APID=$!; sleep 3; }
shot() { import -window root "$OUT/$1.png" 2>/dev/null || true; }

# 1. Window opens and fills the screen
start_app
geom=$(xdotool search --onlyvisible --name '^Ovid$' getwindowgeometry 2>/dev/null | grep Geometry | awk '{print $2}')
[[ "$geom" == "1600x900" ]] || fail "window is $geom, expected the full 1600x900 screen"
pass "window fills the screen ($geom)"

# 2. Type with bold, italic and underline
xdotool type --delay 15 "Plain "
xdotool key ctrl+b; xdotool type --delay 15 "bold"; xdotool key ctrl+b
xdotool type --delay 15 " "
xdotool key ctrl+i; xdotool type --delay 15 "italic"; xdotool key ctrl+i
xdotool type --delay 15 " "
xdotool key ctrl+u; xdotool type --delay 15 "underline"; xdotool key ctrl+u
xdotool type --delay 15 " end."
sleep 0.3; shot 1-typed

# 3. Undo removes the last burst of typing, redo brings it back
sleep 2; xdotool type --delay 15 " oops"; sleep 0.3
xdotool key ctrl+z; sleep 0.2; xdotool key ctrl+y; sleep 0.2; xdotool key ctrl+z; sleep 0.2

# 4. First save asks for a name
xdotool key ctrl+s; sleep 0.6; shot 2-save-prompt
xdotool key ctrl+a; xdotool type --delay 15 "Smoke Test"; xdotool key Return; sleep 0.5
F="$DOCS/Smoke Test.rtf"
[[ -f "$F" ]] || fail "Smoke Test.rtf was not saved"
[[ $(ls "$DOCS" | wc -l) -eq 1 ]] || fail "expected only Smoke Test.rtf, found: $(ls "$DOCS")"
grep -q '\\b bold\\b0' "$F" || fail "bold missing from RTF: $(cat "$F")"
grep -q '\\i italic\\i0' "$F" || fail "italic missing from RTF"
grep -q '\\ul underline\\ulnone' "$F" || fail "underline missing from RTF"
grep -q 'end\.' "$F" || fail "text missing from RTF"
! grep -q "oops" "$F" || fail "undo did not remove the last typing"
pass "saved formatted RTF to ~/Documents/Ovid with undo applied"

# 5. Autosave writes changes without asking
xdotool type --delay 15 " Autosaved words."; sleep 4.5
grep -q 'Autosaved words' "$F" || fail "autosave did not write the change"
pass "autosave wrote the change"

# 6. Switch font, start a new document from the open list, quit with Ctrl+Q
xdotool mousemove 420 20 click 1; sleep 0.3          # Terminal font button
xdotool key ctrl+o; sleep 0.5; shot 3-open-list; xdotool key Escape; sleep 0.3
xdotool mousemove 136 20 click 1; sleep 0.4            # New button, next to Save
xdotool type --delay 15 "Second document, saved on quit."
xdotool key ctrl+q
for _ in $(seq 50); do kill -0 $APID 2>/dev/null || break; sleep 0.1; done
kill -0 $APID 2>/dev/null && fail "Ctrl+Q did not quit"
APID=
grep -q '\\deff2' "$F" || fail "font change to Terminal was not saved"
ls "$DOCS" | grep -q '^Untitled .*\.rtf$' || fail "unsaved new document was not saved on quit"
pass "Ctrl+Q saved everything and quit"

# 7. Reopen: the open list shows both files; open the first one and check the text came back
start_app
xdotool key ctrl+o; sleep 0.5
xdotool key Down Return; sleep 0.5                   # second entry = older file = Smoke Test
shot 4-reopened
xdotool key ctrl+End; xdotool type --delay 15 " Reopened."; xdotool key ctrl+s; sleep 0.4
grep -q 'Reopened' "$F" || fail "reopened document did not save back to the same file"
grep -q '\\b bold\\b0' "$F" || fail "formatting lost after reopening"
pass "reopened the file with formatting and saved back to it"

# 8. Settings remember the font
grep -q '"Terminal"' "$XDG_CONFIG_HOME/ovid/settings.json" || fail "settings did not remember the font"
pass "settings remembered the font"

xdotool key ctrl+q; sleep 2
if grep -E "CRITICAL|WARNING|Unhandled" "$OUT/app.log"; then fail "GTK or .NET printed warnings (above)"; fi
pass "no GTK warnings in the log"
echo "All UI checks passed. Screenshots in $OUT"
