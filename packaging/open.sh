#!/usr/bin/env bash
# Opens the finished download the way a player would, checks that it stays open, and photographs it.
set -uo pipefail
rid=$1; root=$(cd "$(dirname "$0")/.." && pwd); mkdir -p "$root/run/screen"; cd "$root/run/screen"
case $rid in
  linux-*)
    export DISPLAY=:77; Xvfb :77 -screen 0 1400x900x24 >/dev/null 2>&1 & sleep 2; openbox >/dev/null 2>&1 &
    chmod +x "$root"/dist/*.AppImage; APPIMAGE_EXTRACT_AND_RUN=1 "$root"/dist/BillCraft-Launcher-Linux.AppImage > log.txt 2>&1 & sleep 15
    xwininfo -root -tree | grep -i billcraft | tee window.txt; import -window root screen.png
    colours=$(identify -format %k screen.png); echo "colours on screen: $colours"
    [ -s window.txt ] && [ "$colours" -gt 500 ] ;;
  osx-*)
    hdiutil attach "$root"/dist/BillCraft-Launcher-Mac-*.dmg -nobrowse -mountpoint /tmp/bill >/dev/null
    cp -R "/tmp/bill/BillCraft Launcher.app" /tmp/; open "/tmp/BillCraft Launcher.app"; sleep 15
    screencapture -x screen.png || echo "no screenshot allowed here"
    pgrep -fl "BillCraft Launcher" ;;
  win-*)
    "$root/dist/BillCraft-Launcher-Windows.exe" > log.txt 2>&1 & app=$!; sleep 15
    powershell -NoProfile -Command '$p=Get-Process | Where-Object MainWindowTitle -eq "BillCraft Launcher"; if(-not $p){ "no window"; exit 1 }; "window open, $([int]($p.WorkingSet64/1MB)) MB"' ;;
esac
code=$?; cat log.txt 2>/dev/null
[ -n "${app:-}" ] && kill "$app" 2>/dev/null # left open, it would hold the step up
exit $code
