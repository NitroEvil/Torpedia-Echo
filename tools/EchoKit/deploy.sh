#!/usr/bin/env bash
# Builds Echo and this kit and puts both in the test copy of the game.
# Replaces the test copy's mod list: only the game, Echo and the kit stay enabled.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo="$here/../.."
data="${TORPEDIA_TEST_COPY:-$repo/../Torpedia - modding latest}/UserData"
[ -d "$data/Mods" ] || { echo "No test copy at $data" >&2; exit 1; }
dotnet build "$repo/src/TorpediaEcho"
dotnet build "$here"
rm -rf "$data/Mods/Echo" "$data/Mods/EchoKit"
mkdir -p "$data/Mods/EchoKit/Code"
cp -r "$repo/mod" "$data/Mods/Echo"
cp "$here/mod.toml" "$data/Mods/EchoKit/"
cp "$here/bin/Debug/net10.0/EchoKit.dll" "$data/Mods/EchoKit/Code/"
# Every other mod found in the test copy is listed as disabled.
{
  echo "mods = ["
  echo '	{ enabled = true, id = "core" },'
  for toml in "$data"/Mods/*/mod.toml; do
    id=$(sed -n 's/^id *= *"\(.*\)".*/\1/p' "$toml")
    case "$id" in
      "") ;;
      echo|echokit) echo "	{ enabled = true, id = \"$id\" }," ;;
      *) echo "	{ enabled = false, id = \"$id\" }," ;;
    esac
  done
  echo "]"
} > "$data/ModManifest.toml"
