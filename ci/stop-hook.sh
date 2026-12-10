#!/usr/bin/env bash
# ci/stop-hook.sh · Claude Code Stop hook: fast checks before Claude says "done".
# Exit 2 sends the failing output back to Claude, and Claude goes on working.
input="$(cat)"
# Second stop after a failed check: let Claude stop, so it does not loop.
if echo "$input" | grep -q '"stop_hook_active": *true'; then exit 0; fi

cd "${CLAUDE_PROJECT_DIR:-.}"
if ! out="$(ci/check.sh fast 2>&1)"; then
  echo "$out" | tail -n 30 >&2
  exit 2
fi
