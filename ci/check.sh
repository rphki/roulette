#!/usr/bin/env bash
# ci/check.sh · The checks for every change. Exit 0 only when every step passed.
#
#   ci/check.sh           all steps: build, test, semgrep, review
#   ci/check.sh fast      build and test (Git pre-commit, Claude Stop hook)
#   ci/check.sh <step>    one step (the Workbench pipeline calls them one by one)
#   ci/check.sh steps     list the steps of the full run
set -uo pipefail
cd "$(dirname "$0")/.."

STEPS="build test semgrep review"

step_build() {
  dotnet build --nologo -v quiet -clp:ErrorsOnly
}

step_test() {
  dotnet test --nologo -v quiet --logger "console;verbosity=minimal"
}

step_semgrep() {
  command -v semgrep >/dev/null || { echo "semgrep not found"; return 1; }
  # Only new findings block. Findings that main already has are handled separately.
  semgrep scan --config auto --error --quiet --baseline-commit "$(git merge-base main HEAD)" .
}

step_review() {
  ci/review.sh
}

run() {
  echo "== $1"
  if "step_$1"; then
    echo "== $1: passed"
  else
    echo "== $1: FAILED"
    exit 1
  fi
}

case "${1:-all}" in
  all)   for step in $STEPS; do run "$step"; done ;;
  fast)  run build; run test ;;
  steps) echo "$STEPS" ;;
  build|test|semgrep|review) run "$1" ;;
  *)     echo "usage: ci/check.sh [fast|steps|build|test|semgrep|review]"; exit 2 ;;
esac
