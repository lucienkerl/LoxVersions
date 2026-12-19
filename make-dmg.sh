#!/bin/zsh
# Baut die App, signiert sie mit Developer ID, packt sie in build/LoxVersions-<Version>.dmg
# und lässt die DMG von Apple notarisieren.
#
#   SIGN_IDENTITY   Signatur (Standard: erstes "Developer ID Application"-Zertifikat im Schlüsselbund)
#   NOTARY_PROFILE  notarytool-Profil (Standard: LoxVersions), angelegt mit
#                   xcrun notarytool store-credentials "LoxVersions" --apple-id … --team-id …
#   NOTARY_APPLE_ID, NOTARY_PASSWORD, NOTARY_TEAM_ID
#                   statt des Profils (so im GitHub-Workflow)
#
# Ohne Developer-ID-Zertifikat bleibt es bei der Ad-hoc-Signatur aus build.sh,
# ohne notarytool-Profil wird nur signiert, nicht notarisiert.
set -euo pipefail
cd "$(dirname "$0")"
./build.sh

APP=build/LoxVersions.app
VERSION=$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' "$APP/Contents/Info.plist")
DMG="build/LoxVersions-$VERSION.dmg"
NOTARY_PROFILE=${NOTARY_PROFILE:-LoxVersions}
SIGN_IDENTITY=${SIGN_IDENTITY:-$(security find-identity -v -p codesigning | sed -n 's/.*"\(Developer ID Application: .*\)"/\1/p' | head -1)}

if [[ -n "$SIGN_IDENTITY" ]]; then
  echo "Signiere mit: $SIGN_IDENTITY"
  codesign --force --options runtime --timestamp --sign "$SIGN_IDENTITY" "$APP"
  codesign --verify --strict --verbose=2 "$APP"
else
  echo "Kein Developer-ID-Zertifikat gefunden: bleibt ad-hoc signiert."
fi

STAGE=build/dmg
rm -rf "$STAGE"; mkdir -p "$STAGE"
ditto "$APP" "$STAGE/LoxVersions.app"
ln -s /Applications "$STAGE/Programme"
hdiutil create -quiet -volname "LoxVersions $VERSION" -srcfolder "$STAGE" -format UDZO -ov "$DMG"
rm -rf "$STAGE"

if [[ -n "$SIGN_IDENTITY" ]]; then
  codesign --force --timestamp --sign "$SIGN_IDENTITY" "$DMG"

  NOTARY_AUTH=()
  if [[ -n "${NOTARY_APPLE_ID:-}" && -n "${NOTARY_PASSWORD:-}" && -n "${NOTARY_TEAM_ID:-}" ]]; then
    NOTARY_AUTH=(--apple-id "$NOTARY_APPLE_ID" --password "$NOTARY_PASSWORD" --team-id "$NOTARY_TEAM_ID")
  elif xcrun notarytool history --keychain-profile "$NOTARY_PROFILE" >/dev/null 2>&1; then
    NOTARY_AUTH=(--keychain-profile "$NOTARY_PROFILE")
  fi

  if (( ${#NOTARY_AUTH} > 0 )); then
    echo "Notarisiere (dauert meist 1–5 Minuten) …"
    xcrun notarytool submit "$DMG" "${NOTARY_AUTH[@]}" --wait
    xcrun stapler staple "$DMG"
    xcrun stapler validate "$DMG"
    spctl --assess --type open --context context:primary-signature --verbose=2 "$DMG"
  else
    echo "Keine Notarisierungs-Zugangsdaten: DMG ist signiert, aber nicht notarisiert."
  fi
fi

echo "Fertig: $PWD/$DMG"
