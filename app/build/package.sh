#!/usr/bin/env bash
# Builds the release packages (runs on Linux, no Mac needed):
#   ma2apcmini-<version>-windows-x64.zip   single ma2apcmini.exe
#   ma2apcmini-<version>-macos-arm64.zip   ma2apcmini.app (Apple Silicon)
#   ma2apcmini-<version>-macos-x64.zip     ma2apcmini.app (Intel)
# Usage: package.sh <version> [outdir]   (SENTRY_DSN in the environment is baked in)
set -euo pipefail
VERSION="${1:?version}"
OUT="$(realpath -m "${2:-publish}")"
HERE="$(cd "$(dirname "$0")/.." && pwd)"
PROJ="$HERE/Ma2ApcMini.App/Ma2ApcMini.App.csproj"
rm -rf "$OUT/stage"; mkdir -p "$OUT/stage"
COMMON=(-c Release --self-contained true -p:Version="$VERSION" -p:SentryDsn="${SENTRY_DSN:-}" -p:DebugType=none)

# Windows: one exe
dotnet publish "$PROJ" -r win-x64 "${COMMON[@]}" -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "$OUT/stage/win"
( cd "$OUT/stage/win" && zip -q -9 "$OUT/ma2apcmini-$VERSION-windows-x64.zip" ma2apcmini.exe )

# macOS: .app bundle
for arch in arm64 x64; do
  APP="$OUT/stage/mac-$arch/ma2apcmini.app"
  dotnet publish "$PROJ" -r "osx-$arch" "${COMMON[@]}" -o "$APP/Contents/MacOS"
  mkdir -p "$APP/Contents/Resources"
  cp "$HERE/Ma2ApcMini.App/Assets/app.icns" "$APP/Contents/Resources/ma2apcmini.icns"
  sed "s/@VERSION@/$VERSION/g" "$HERE/build/Info.plist" > "$APP/Contents/Info.plist"
  chmod +x "$APP/Contents/MacOS/ma2apcmini"
  # zip keeps the executable bit; macOS Archive Utility unpacks it as an app
  ( cd "$OUT/stage/mac-$arch" && zip -q -r -y -9 "$OUT/ma2apcmini-$VERSION-macos-$arch.zip" ma2apcmini.app )
done
# the unsigned bundles for the signing job on the farm Mac (tar keeps exec bits and symlinks)
tar -cf "$OUT/ma2apcmini-$VERSION-mac-apps.tar" -C "$OUT/stage" mac-arm64 mac-x64
rm -rf "$OUT/stage"
ls -la "$OUT"
