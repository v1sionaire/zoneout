#!/bin/bash
# Builds macos/build/ZoneOut.app. Set SIGN_ID to sign with your own certificate.
set -euo pipefail
cd "$(dirname "$0")"

swift build -c release
app=build/ZoneOut.app
rm -rf "$app" build/AppIcon.iconset
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$(swift build -c release --show-bin-path)/ZoneOut" "$app/Contents/MacOS/"
cp Info.plist "$app/Contents/"
swift make-icon.swift ../src/zoneout/gui/resources/zoneout.png build/AppIcon.iconset
iconutil -c icns build/AppIcon.iconset -o "$app/Contents/Resources/AppIcon.icns"
rm -rf build/AppIcon.iconset
codesign --force --sign "${SIGN_ID:--}" "$app"
echo "Built $PWD/$app"
