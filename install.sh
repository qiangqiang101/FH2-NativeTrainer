#!/bin/sh
# Builds NativeTrainer.dll and copies it into the game's Platform.NET mods folder; a running game reloads it by itself.
# Usage: sh install.sh [path to azimuth-windows]   (default D:/Games/FH2/azimuth-windows)
GAME="${1:-D:/Games/FH2/azimuth-windows}"
MODS="$GAME/fh2-mods-dotnet"
DEST="$MODS/NativeTrainer"
OUT="$(dirname "$0")/NativeTrainer/bin/Release/net10.0"
[ -d "$MODS" ] || { echo "no fh2-mods-dotnet folder at $MODS (is FH2ModPlatform.NET installed?)"; exit 1; }
dotnet build "$(dirname "$0")/NativeTrainer/NativeTrainer.vbproj" -c Release \
  -p:FH2Sdk="$GAME/fh2-mods/dotnet/FH2ModPlatform.dll" || exit 1
mkdir -p "$DEST"
cp "$OUT"/NativeTrainer.dll "$OUT"/NativeTrainer.pdb "$OUT"/NativeTrainer.deps.json \
   "$OUT"/NativeTrainer.runtimeconfig.json "$DEST/" && echo "installed to $DEST"
