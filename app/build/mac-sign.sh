#!/usr/bin/env bash
# build-command for farmhaus-apple (distribution: developer-id), runs on the farm Mac.
# Takes the two .app bundles built by the Linux job, signs them with the Developer ID
# (inside out, hardened runtime), notarizes them and zips them into release/.
# Provided by farmhaus-apple: FH_SIGN_IDENTITY, CSC_KEYCHAIN, FH_NOTARIZE_APP.
set -euo pipefail
VERSION="${GITHUB_REF_NAME#vapp-}"
HERE="$(cd "$(dirname "$0")" && pwd)"
ENT="$HERE/entitlements.plist"
OUT="release"
rm -rf "$OUT" mac-apps && mkdir -p "$OUT" mac-apps

fh-artifact download "ma2apcmini-mac-apps-$VERSION" --run --output mac-apps
tar -xf mac-apps/*.tar -C "$OUT"

sign() { codesign --force --options runtime --timestamp --keychain "$CSC_KEYCHAIN" --sign "$FH_SIGN_IDENTITY" "$@"; }

for arch in arm64 x64; do
  APP="$OUT/mac-$arch/ma2apcmini.app"
  [ -d "$APP" ] || { echo "::error::$APP fehlt"; exit 1; }
  # all Mach-O files except the main executable first, then the bundle (which signs the main executable)
  while IFS= read -r -d '' f; do
    if [ "$(basename "$f")" != "ma2apcmini" ] && file -b "$f" | grep -q "Mach-O"; then
      sign "$f"
    fi
  done < <(find "$APP/Contents/MacOS" -type f -print0)
  sign --entitlements "$ENT" "$APP"
  codesign --verify --strict --deep "$APP"
  "$FH_NOTARIZE_APP" "$APP"
  ditto -c -k --keepParent "$APP" "$OUT/ma2apcmini-$VERSION-macos-$arch.zip"
done
ls -la "$OUT"
