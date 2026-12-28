#!/bin/bash
# Usage: ./build.sh [debug] [output folder]
set -euo pipefail
cd "$(dirname "$0")"
FLAGS=(-O); [ "${1:-}" = debug ] && FLAGS=("${OPT:--Onone}" -DDEBUG)
OUT="${2:-build}"; APP="$OUT/NotchHub.app"; ARCH=$(uname -m)
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp Info.plist "$APP/Contents/"
# Test builds get their own identity, so they never share settings with the installed app.
[ "${1:-}" = debug ] && plutil -replace CFBundleIdentifier -string local.notchhub.selftest "$APP/Contents/Info.plist"
cp Bridge/nowplaying.pl Icon/AppIcon.icns "$APP/Contents/Resources/"
clang -dynamiclib -fobjc-arc -arch arm64 -arch arm64e -arch x86_64 -framework Foundation \
  Bridge/NowPlayingBridge.m -o "$APP/Contents/Resources/NowPlayingBridge.dylib"
swiftc "${FLAGS[@]}" -swift-version 5 -target "$ARCH-apple-macos14.0" -parse-as-library Sources/*.swift -o "$APP/Contents/MacOS/NotchHub"
codesign -f -s - "$APP/Contents/Resources/NowPlayingBridge.dylib" 2>/dev/null
codesign -f -s - "$APP"
echo "Tayyor: $APP"
