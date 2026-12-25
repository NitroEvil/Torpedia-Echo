#!/usr/bin/env bash
# start.sh <run name>: runs the test copy until it quits, taking console commands from run/cmds.txt (see send.sh)
# and logging to run/<run name>.log. Its user profile is run/home, so the real game's settings and logs stay untouched.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$here/run/home"
home=$(cygpath -w "$here/run/home")
: > "$here/run/cmds.txt"
log="$here/run/$1.log"
: > "$log"
echo "$1" > "$here/run/current"
cd "${TORPEDIA_TEST_COPY:-$here/../../../Torpedia - modding latest}"
USERPROFILE="$home" LOCALAPPDATA="$home\\AppData\\Local" APPDATA="$home\\AppData\\Roaming" \
  TORPEDIA_STDIN_COMMANDS=1 ./TorpediaML.exe --debug --windowed 2>&1 \
  < <(tail -n +1 -s 0.05 -f --pid=$$ "$here/run/cmds.txt" 2>/dev/null) | sed -u 's/\x1b\[[0-9;]*m//g' > "$log"
