#!/usr/bin/env bash
# ci/mr.sh · A merge request with local Git. Run it in the main checkout, on main.
#
#   ci/mr.sh implement <name> <spec.md>   Claude implements the spec on mr/<name>
#   ci/mr.sh diff <name>                  show what the branch changes
#   ci/mr.sh approve <name>               merge into main, clean up
#   ci/mr.sh reject <name>                drop the branch, clean up
set -euo pipefail
cd "$(dirname "$0")/.."

name="${2:?usage: ci/mr.sh implement|diff|approve|reject <name> [spec.md]}"
branch="mr/$name"
folder="../$(basename "$PWD")-worktrees/$name"

case "$1" in
  implement)
    spec="$(cat "$3")"
    # Own branch, own folder. main stays as it is.
    git worktree add -b "$branch" "$folder" main
    cd "$folder"
    # Claude may edit files in this folder and run the checks. Nothing else.
    claude -p "Implement this change spec. Follow AGENTS.md.
Run ci/check.sh fast before you finish.

$spec" \
      --permission-mode acceptEdits \
      --allowedTools "Bash(dotnet *)" "Bash(ci/check.sh *)"
    # The script decides, not Claude: commit only when the checks pass.
    ci/check.sh fast
    git add -A
    git commit -m "$name"
    git diff --stat main...HEAD
    ;;
  diff)
    git diff "main...$branch"
    ;;
  approve)
    git merge --no-ff "$branch" -m "Merge $branch"
    git worktree remove "$folder"
    git branch -d "$branch"
    ;;
  reject)
    git worktree remove --force "$folder"
    git branch -D "$branch"
    ;;
esac
