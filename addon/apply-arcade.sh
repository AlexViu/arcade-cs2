#!/usr/bin/env bash
# Inserts arcade.xml / arcade.css into RandomPicksHud's combined layout, replacing a previous Arcade block.
# Usage: apply-arcade.sh <panorama dir>   (the folder holding layout/custom_game and styles/custom_game)
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
dir="${1:?panorama dir}"
xml="$dir/layout/custom_game/randompicks_hud.xml"
css="$dir/styles/custom_game/randompicks_hud.css"
stamp=$(date +%Y%m%d-%H%M%S)

cp "$xml" "$xml.bak-$stamp"
cp "$css" "$css.bak-$stamp"

# XML: drop the old block, then insert before the closing tag of the RpHud panel (the last "\t</Panel>")
awk -v block="$here/arcade.xml" '
  /<!-- Arcade:begin/ { skip = 1 }
  skip { if (/<!-- Arcade:end -->/) skip = 0; next }
  { lines[++n] = $0 }
  END {
    for (i = n; i > 0; i--) if (lines[i] == "\t</Panel>") { at = i; break }
    if (!at) { print "closing </Panel> not found" > "/dev/stderr"; exit 1 }
    for (i = 1; i <= n; i++) {
      if (i == at) while ((getline l < block) > 0) print l
      print lines[i]
    }
  }' "$xml" > "$xml.tmp" && mv "$xml.tmp" "$xml"

# CSS: drop the old block and append the new one
awk '
  /\/\* Arcade:begin/ { skip = 1 }
  skip { if (/\/\* Arcade:end \*\//) skip = 0; next }
  { print }' "$css" > "$css.tmp"
printf '\n' >> "$css.tmp"
cat "$here/arcade.css" >> "$css.tmp"
mv "$css.tmp" "$css"

echo "updated $xml"
echo "updated $css (backups: .bak-$stamp)"
