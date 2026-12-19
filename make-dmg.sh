#!/bin/zsh
# Baut die App und packt sie in build/LoxVersions-<Version>.dmg
set -euo pipefail
cd "$(dirname "$0")"
./build.sh
VERSION=$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' build/LoxVersions.app/Contents/Info.plist)
STAGE=build/dmg
rm -rf "$STAGE"; mkdir -p "$STAGE"
ditto build/LoxVersions.app "$STAGE/LoxVersions.app"
ln -s /Applications "$STAGE/Programme"
DMG="build/LoxVersions-$VERSION.dmg"
hdiutil create -quiet -volname "LoxVersions $VERSION" -srcfolder "$STAGE" -format UDZO -ov "$DMG"
rm -rf "$STAGE"
echo "Fertig: $PWD/$DMG"
