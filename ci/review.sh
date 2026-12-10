#!/usr/bin/env bash
# ci/review.sh · Claude reviews the change against main.
# Exit 0 only when the run succeeded and Claude found nothing blocking.
set -uo pipefail
cd "$(dirname "$0")/.."

command -v claude >/dev/null || { echo "claude not found"; exit 1; }
command -v jq >/dev/null || { echo "jq not found"; exit 1; }

base="$(git merge-base main HEAD)"
schema='{"type":"object","properties":{"blocking":{"type":"boolean"},"findings":{"type":"array","items":{"type":"string"}}},"required":["blocking","findings"]}'
prompt="Review the change in 'git diff $base...HEAD'. Read AGENTS.md for the project rules. \
Do not run build or tests, other steps of the check do that. \
Set blocking to true only for a bug, a security problem or changed behavior without a test. \
List each finding as one short sentence with file and line."

# Read-only profile. The branch's own hooks do not run in the review.
out="$(claude -p "$prompt" \
  --permission-mode dontAsk \
  --allowedTools "Read,Grep,Glob,Bash(git diff *),Bash(git log *),Bash(git show *)" \
  --settings '{"disableAllHooks": true}' \
  --max-turns 20 \
  --output-format json \
  --json-schema "$schema" < /dev/null)"

echo "$out" | jq -r '.structured_output.findings[]? | "- " + .'

# The script decides, not Claude's exit code.
echo "$out" | jq -e '.subtype == "success" and .structured_output.blocking == false' >/dev/null
