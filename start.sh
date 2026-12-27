#!/usr/bin/env bash
# start.sh · Builds and starts the four services in one terminal. Ctrl+C stops them all.
set -euo pipefail
cd "$(dirname "$0")"

# Building first keeps the services from building shared projects at the same time.
dotnet build Roulette.slnx

run() {
  dotnet run --project "src/$1" --no-build --no-launch-profile -- --urls "http://localhost:$2"
}

# When the game ends, the services in the background end too.
trap 'trap - EXIT TERM; kill 0' EXIT TERM

run Leaderboard.Api 5102 &
run Identity.Api 5103 &
run Wallet.Api 5104 &
run Game.Api 5101
