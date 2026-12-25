#!/usr/bin/env bash
# Rebuilds the "Echo Cave" world the in-game tests load, from any open-water world with caves loaded in the running
# game (see start.sh and send.sh): a titanium ship with a wired, crewed and loaded echo tube on top, hanging at
# neutral over a cave. make-cave-save.sh <x> <y>: where the ship's origin goes.
set -euo pipefail
cd "$(dirname "$0")"
cable=()
for x in $(seq 9 36); do cable+=("echoput Cable $x 2"); done
./send.sh 1 "autosave off" "paused on" \
  "testvessel TitaniumBallastTank,WoodHelm,BatteryMedium,SteamGenerator,StowPoint,LifeRaftLauncher" "sleep 1" \
  "echoput TitaniumBallastTank 25 2" "echoput TitaniumBallastTank 30 2" "echobuild 36 5" "${cable[@]}" \
  "echoput Cable 36 3" "echoput Cable 36 4" "echoput Cable 36 5" \
  "echoput Ladder 35 2" "echoput Ladder 35 3" "echoput Ladder 35 4" \
  "echoload" "echoload" "echoload" "subat $1 $2" "echotrim" "echoman" "paused off" "sleep 1" "echotrim" "sleep 12" \
  "echotrim" "echostate" "echohull" | grep -E "state|hull|trim|man:|refused|False" || true
