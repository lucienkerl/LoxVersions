#!/bin/zsh
# Baut die Windows-App auf dem Mac (oder Linux) für x64 und ARM64 → build/windows/
set -euo pipefail
cd "$(dirname "$0")/.."
VERSION=${1:-$(sed -n 's#.*<Version>\(.*\)</Version>.*#\1#p' windows/LoxVersions.Windows/LoxVersions.Windows.csproj)}
mkdir -p build/windows
for RID in win-x64 win-arm64; do
  dotnet publish windows/LoxVersions.Windows -c Release -r $RID -o build/windows/$RID -p:Version=$VERSION
  cp build/windows/$RID/LoxVersions.exe build/windows/LoxVersions-$VERSION-$RID.exe
done
ls -lh build/windows/*.exe
