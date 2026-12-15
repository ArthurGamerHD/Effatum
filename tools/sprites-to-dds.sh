#!/usr/bin/env bash
# Converts the sprites (Assets/Textures/Sprites/<Group>/*.png, e.g. Tools, Modes) into the mod's DDS icons
# (BuildersToolkit/Content/Textures/BuildersToolkit/<Group>/*.dds): BC7 with premultiplied alpha, as Space Engineers
# loads mod LCD textures only from .dds (same settings as Arthur's LCD Mod png-to-dds.sh).
# Sprites that are not square with sides a multiple of 4 (BC7 blocks) are first centred on a transparent square
# (ImageMagick), so they draw undistorted in square slots.
# texconv: TEXCONV_CMD, texconv(.exe) on PATH, or Assets/Textures/texconv.exe (run through wine off Windows).
set -euo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd -P)"
SOURCE="$ROOT/Assets/Textures/Sprites"
TARGET_ROOT="$ROOT/BuildersToolkit/BuildersToolkit/Content/Textures/BuildersToolkit"

if [[ -n "${TEXCONV_CMD:-}" ]]; then
  TEXCONV=("$TEXCONV_CMD")
elif command -v texconv >/dev/null 2>&1; then
  TEXCONV=(texconv)
elif [[ "$(uname -s)" == MINGW* || "$(uname -s)" == MSYS* ]]; then
  TEXCONV=("$ROOT/Assets/Textures/texconv.exe")
else
  TEXCONV=(wine "$ROOT/Assets/Textures/texconv.exe")
fi
MAGICK=(magick)
command -v magick >/dev/null 2>&1 || MAGICK=(convert)

WORK="$(mktemp -d)"
trap 'rm -rf -- "$WORK"' EXIT

for group in "$SOURCE"/*/; do
  group="$(basename "$group")"
  target="$TARGET_ROOT/$group"
  mkdir -p "$target"
  for png in "$SOURCE/$group"/*.png; do
    name="$(basename "${png%.*}")"
    read -r w h < <("${MAGICK[@]}" identify -format '%w %h\n' "$png")
    side=$(( (w > h ? w : h) + 3 ))
    side=$(( side - side % 4 ))
    if (( w == side && h == side )); then
      cp -f -- "$png" "$WORK/$name.png"
    else
      "${MAGICK[@]}" "$png" -background none -gravity center -extent "${side}x${side}" "PNG32:$WORK/$name.png"
    fi
    # Relative names only: a Windows texconv cannot parse Unix absolute paths.
    (cd "$WORK" && "${TEXCONV[@]}" "$name.png" -nologo -y -f BC7_UNORM -pmalpha -o . >/dev/null)
    dds="$WORK/$name.DDS"
    [[ -f "$dds" ]] || dds="$WORK/$name.dds"
    mv -f -- "$dds" "$target/$name.dds"
    rm -f -- "$WORK/$name.png"
    echo "$group/$name.png -> $target/$name.dds"
  done
done
