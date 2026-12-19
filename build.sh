#!/bin/zsh
# Baut LoxVersions.app in ./build (ad-hoc signiert).
set -euo pipefail
cd "$(dirname "$0")"
# Version kommt im Release-Workflow aus dem Tag (z. B. v1.2.0 → 1.2.0)
VERSION=${VERSION:-1.1.0}
BUILD_NUMBER=${BUILD_NUMBER:-$VERSION}
swift build -c release
BIN="$(swift build -c release --show-bin-path)/LoxVersions"
APP=build/LoxVersions.app
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/LoxVersions"
# Icons (erzeugt mit: swift tools/make-icons.swift)
cp Resources/AppIcon.icns Resources/MenuBarIcon*.png "$APP/Contents/Resources/"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>local.loxversions</string>
  <key>CFBundleName</key><string>LoxVersions</string>
  <key>CFBundleDisplayName</key><string>LoxVersions</string>
  <key>CFBundleExecutable</key><string>LoxVersions</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$BUILD_NUMBER</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSUIElement</key><true/>
  <key>CFBundleDevelopmentRegion</key><string>de</string>
  <key>NSHumanReadableCopyright</key><string>Privates Werkzeug</string>
</dict></plist>
PLIST
codesign --force --sign - "$APP"
echo "Fertig: $PWD/$APP"
