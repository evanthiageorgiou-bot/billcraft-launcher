#!/usr/bin/env bash
# Makes the download for one system: pack.sh RID VERSION. Run on that system.
set -euo pipefail
rid=$1; version=$2; root=$(cd "$(dirname "$0")/.." && pwd); out=$root/dist; build=$out/$rid
rm -rf "$build"; mkdir -p "$out"
case $rid in
  win-*)
    dotnet publish "$root/app" -c Release -r "$rid" -p:PublishSingleFile=true -p:Version="$version" -o "$build"
    cp "$build/BillCraft Launcher.exe" "$out/BillCraft-Launcher-Windows.exe" ;;
  linux-*)
    dotnet publish "$root/app" -c Release -r "$rid" -p:PublishSingleFile=true -p:Version="$version" -o "$build"
    dir=$build/AppDir; mkdir -p "$dir/usr/bin"
    cp "$build/BillCraft Launcher" "$dir/usr/bin/billcraft-launcher"; chmod +x "$dir/usr/bin/billcraft-launcher"
    cp "$root/packaging/billcraft-launcher.desktop" "$dir/"; cp "$root/app/Assets/icon.png" "$dir/billcraft-launcher.png"
    printf '#!/bin/sh\nexec "$(dirname "$(readlink -f "$0")")/usr/bin/billcraft-launcher" "$@"\n' > "$dir/AppRun"; chmod +x "$dir/AppRun"
    curl -fsSL -o "$build/appimagetool" https://github.com/AppImage/appimagetool/releases/download/1.9.0/appimagetool-x86_64.AppImage
    echo "46fdd785094c7f6e545b61afcfb0f3d98d8eab243f644b4b17698c01d06083d1  $build/appimagetool" | sha256sum -c - || { sha256sum "$build/appimagetool"; exit 1; }
    chmod +x "$build/appimagetool"
    ARCH=x86_64 "$build/appimagetool" --appimage-extract-and-run "$dir" "$out/BillCraft-Launcher-Linux.AppImage" ;;
  osx-*)
    dotnet publish "$root/app" -c Release -r "$rid" --self-contained true -p:DebugType=none -p:PublishReadyToRun=true -p:Version="$version" -o "$build/files"
    app="$build/BillCraft Launcher.app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$build/files/" "$app/Contents/MacOS/"
    sed "s/VERSION/$version/" "$root/packaging/Info.plist" > "$app/Contents/Info.plist"
    set=$build/icon.iconset; mkdir -p "$set"
    for s in 16 32 128 256; do sips -z $s $s "$root/app/Assets/icon.png" --out "$set/icon_${s}x$s.png" >/dev/null; done
    iconutil -c icns "$set" -o "$app/Contents/Resources/icon.icns"
    codesign --force --deep --sign - "$app"; codesign --verify --deep --strict "$app"
    name=$([ "$rid" = osx-arm64 ] && echo AppleSilicon || echo Intel)
    mkdir "$build/dmg"; cp -R "$app" "$build/dmg/"; ln -s /Applications "$build/dmg/Applications"
    hdiutil create -volname "BillCraft Launcher" -srcfolder "$build/dmg" -ov -format UDZO "$out/BillCraft-Launcher-Mac-$name.dmg" ;;
esac
ls -la "$out"
