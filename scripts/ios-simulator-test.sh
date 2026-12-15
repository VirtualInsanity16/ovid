#!/usr/bin/env bash
# Runs the iPhone app on the iOS Simulator (macOS only): installs it, runs the built-in self-test,
# and takes a screenshot of the page in each of the three fonts.
#   scripts/ios-simulator-test.sh path/to/Ovid.app [output-dir]
set -euo pipefail

APP="${1:?path to Ovid.app}"
OUT="${2:-ios-test-output}"
BUNDLE_ID="io.github.virtualinsanity16.ovid"
mkdir -p "$OUT"

# Newest iPhone simulator that this Xcode offers (prefers a plain "iPhone NN" over Pro/Max/Plus/e).
DEVICE=$(xcrun simctl list devices available -j | python3 -c '
import json, re, sys
data = json.load(sys.stdin)["devices"]
best = None
for runtime, devices in data.items():
    if "iOS" not in runtime: continue
    ver = tuple(int(x) for x in re.findall(r"\d+", runtime.split("iOS")[-1]))
    for d in devices:
        m = re.fullmatch(r"iPhone (\d+)( Pro)?", d["name"])
        if not m: continue
        key = (ver, int(m.group(1)), m.group(2) is None)
        if best is None or key > best[0]: best = (key, d["udid"], d["name"], runtime)
if not best: sys.exit("no iPhone simulator found")
print(best[1]); print(best[2] + " / " + best[3].split(".")[-1], file=sys.stderr)
')
echo "Simulator: $DEVICE"
xcrun simctl boot "$DEVICE" 2>/dev/null || true
xcrun simctl bootstatus "$DEVICE" -b
xcrun simctl ui "$DEVICE" appearance dark || true
# Tidy status bar in screenshots (Ovid hides it anyway; this only matters on the Open sheet).
xcrun simctl status_bar "$DEVICE" override --time "9:41" --batteryState charged --batteryLevel 100 || true

xcrun simctl install "$DEVICE" "$APP"

# 1. Self-test inside the real app.
xcrun simctl launch --terminate-running-process "$DEVICE" "$BUNDLE_ID" -OvidSelfTest
DATA=$(xcrun simctl get_app_container "$DEVICE" "$BUNDLE_ID" data)
RESULT="$DATA/Library/Caches/ovid-selftest.txt"
for _ in $(seq 1 60); do
  [[ -f "$RESULT" ]] && grep -q '^RESULT:' "$RESULT" && break
  sleep 1
done
if [[ ! -f "$RESULT" ]]; then
  echo "::error::The iPhone app's self-test did not finish (the app may have crashed on launch)."
  xcrun simctl spawn "$DEVICE" log show --last 2m --predicate 'process == "Ovid"' --style compact | tail -80 || true
  exit 1
fi
cp "$RESULT" "$OUT/selftest.txt"
cat "$RESULT"
grep '^FAIL' "$RESULT" | sed 's/^/::error::Self-test: /' || true

# 2. A screenshot of the demo page in each font, keyboard up as you'd see it while writing.
for FONT in Typewriter Terminal TimesNewRoman; do
  xcrun simctl launch --terminate-running-process "$DEVICE" "$BUNDLE_ID" -OvidDemo "$FONT"
  sleep 4
  xcrun simctl io "$DEVICE" screenshot "$OUT/ovid-iphone-$FONT.png"
  # Still running? (A crash after launch would show up here.)
  if ! xcrun simctl spawn "$DEVICE" launchctl list | grep -q "$BUNDLE_ID"; then
    echo "::error::Ovid stopped running after opening the $FONT demo page."
    exit 1
  fi
done
xcrun simctl terminate "$DEVICE" "$BUNDLE_ID" || true

grep -q '^RESULT: PASS' "$RESULT"
