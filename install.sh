#!/bin/sh
# Builds NativeTrainer.dll and copies it into the game's Platform.NET mods folder; a running game reloads it by itself.
# Usage: sh install.sh [path to azimuth-windows] [ff]   (default D:/Games/FH2/azimuth-windows)
#   ff: for Forza Horizon 2 Presents Fast & Furious (fh2ff-mods-dotnet)
GAME="${1:-D:/Games/FH2/azimuth-windows}"
if [ "$2" = "ff" ]; then MODS_DIR=fh2ff-mods; else MODS_DIR=fh2-mods; fi
MODS="$GAME/$MODS_DIR-dotnet"
DEST="$MODS/NativeTrainer"
OUT="$(dirname "$0")/NativeTrainer/bin/Release/net10.0"
[ -d "$MODS" ] || { echo "no $MODS_DIR-dotnet folder at $MODS (is FH2ModPlatform.NET installed?)"; exit 1; }
dotnet build "$(dirname "$0")/NativeTrainer/NativeTrainer.vbproj" -c Release || exit 1
mkdir -p "$DEST"
cp "$OUT"/NativeTrainer.dll "$OUT"/NativeTrainer.pdb "$OUT"/NativeTrainer.deps.json \
   "$OUT"/NativeTrainer.runtimeconfig.json "$DEST/" && echo "installed to $DEST"
