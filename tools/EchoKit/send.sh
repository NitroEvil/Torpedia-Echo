#!/usr/bin/env bash
# send.sh <seconds> <command>...: sends console commands to the running game, waits, and prints the new log lines.
# A command such as "sleep 5" pauses before the next one.
set -euo pipefail
run=$(cd "$(dirname "$0")" && pwd)/run
log="$run/$(cat "$run/current").log"
before=$(wc -l < "$log")
wait=$1
shift
for command in "$@"; do
  case "$command" in
    sleep*) $command ;;
    *) echo "$command" >> "$run/cmds.txt" ;;
  esac
done
sleep "$wait"
tail -n +$((before + 1)) "$log" | cut -c1-600
