#!/bin/zsh
# Render AppShotsSource/<name>.html to Resources/AppShots/<name>.png at 1520x832.
SRC="$(cd "$(dirname "$0")" && pwd)"
OUT="$SRC/../Assets/MultiZone/Resources/AppShots"
mkdir -p "$OUT"
for n in "$@"; do
  "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new --disable-gpu --hide-scrollbars \
    --window-size=1520,832 --screenshot="$OUT/$n.png" "file://$SRC/$n.html" >/dev/null 2>&1
  sips -g pixelWidth -g pixelHeight "$OUT/$n.png" | tail -2 | tr '\n' ' '; echo " $n"
done
