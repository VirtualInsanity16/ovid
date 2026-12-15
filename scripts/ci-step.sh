#!/usr/bin/env bash
# Runs a CI command and, if it fails, reports its last lines as a GitHub error annotation,
# so the reason shows on the pull request without opening the full log.
#   scripts/ci-step.sh "Step name" command args...
set -uo pipefail
NAME="$1"; shift
LOG=$(mktemp)
"$@" 2>&1 | tee "$LOG"
STATUS=${PIPESTATUS[0]}
if [[ $STATUS -ne 0 ]]; then
  # Errors first (compiler/MSBuild), then the tail of the output.
  { grep -E "error|Error|ERROR|FAIL" "$LOG" | grep -v "0 Error" | sort -u | head -25; echo "--- last lines ---"; tail -25 "$LOG"; } \
    | cut -c1-400 | python3 -c 'import sys; t=sys.stdin.read().replace("%","%25").replace("\r","").replace("\n","%0A"); print("::error title='"$NAME"' failed::"+t[:60000])'
fi
exit $STATUS
