#!/bin/bash
# Build an Apple Silicon bundle using the matching stock install for unmodified cores and resources.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
stock="${1:-/Applications/v2rayN.app}"
build="${2:-$here/build}"
app="$build/v2rayN Ping0.app"
release="$build/published"
plist="$app/Contents/Info.plist"
mac="$app/Contents/MacOS"
resources="$app/Contents/Resources"
test "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$stock/Contents/Info.plist")" = 7.25.6
/usr/bin/lipo "$stock/Contents/MacOS/v2rayN" -verify_arch arm64
if [[ -e "$app" ]]; then
    echo "Output already exists: $app" >&2
    exit 1
fi
mkdir -p "$release"
if [[ "${USE_PUBLISHED:-0}" != 1 ]]; then
    dotnet publish "$here/../v2rayN/v2rayN.Desktop/v2rayN.Desktop.csproj" -c Release -r osx-arm64 -p:SelfContained=true -p:DebugType=None -p:DebugSymbols=false "-p:PathMap=$root=/_/v2rayN-Ping0" -m:1 -p:UseSharedCompilation=false -p:BuildInParallel=false -o "$release"
    swiftc -O -target arm64-apple-macos14.0 -module-cache-path "$build/swift-cache" "$here/Ping0Reader.swift" -o "$release/Ping0Reader"
fi
test -x "$release/Ping0Reader" && test -x "$release/v2rayN"
mkdir -p "$mac" "$app/Contents/Resources"
cp "$stock/Contents/Info.plist" "$plist"
cp "$stock/Contents/Resources/AppIcon.icns" "$app/Contents/Resources/"
cp "$here/../LICENSE" "$resources/LICENSE.txt"
cp "$here/../THIRD-PARTY.md" "$resources/"
cp -R "$here/../licenses" "$resources/"
cp "$here/../v2rayN/GlobalHotKeys/LICENSE" "$resources/licenses/GlobalHotKeys-LICENSE.txt"
cp "$stock/Contents/MacOS/AmazTool" "$mac/"
cp "$stock/Contents/MacOS/NotStoreConfigHere.txt" "$resources/"
# Only ship the matching upstream runtime files. Never copy user profiles or extra files.
mkdir -p "$resources/bin"/{xray,sing_box,mihomo,srss}
for file in Country.mmdb geoip-only-cn-private.dat geoip.dat geoip.metadb geosite.dat xray/xray sing_box/sing-box mihomo/mihomo; do
    cp "$stock/Contents/MacOS/bin/$file" "$resources/bin/$file"
done
for file in geoip-cn geoip-facebook geoip-fastly geoip-google geoip-netflix geoip-private geoip-telegram geoip-twitter geosite-category-ads-all geosite-cn geosite-geolocation-cn geosite-gfw geosite-google geosite-private; do
    cp "$stock/Contents/MacOS/bin/srss/$file.srs" "$resources/bin/srss/"
done
cp "$release"/{v2rayN.icns,v2rayN.png} "$resources/"
ln -s ../Resources/bin "$mac/bin"
ln -s ../Resources/NotStoreConfigHere.txt "$mac/NotStoreConfigHere.txt"
cp "$release"/{v2rayN,Ping0Reader} "$mac/"
cp "$release"/*.dylib "$mac/"
chmod 755 "$mac/v2rayN" "$mac/Ping0Reader" "$mac"/*.dylib
/usr/libexec/PlistBuddy -c 'Set :CFBundleDisplayName v2rayN Ping0' -c 'Set :CFBundleName v2rayN Ping0' -c 'Set :CFBundleIdentifier local.v2rayN.Ping0' -c 'Set :LSMinimumSystemVersion 14.0' -c 'Add :CFBundleVersion string 7.25.6' "$plist"
plutil -lint "$plist"
codesign --force --sign - --identifier local.v2rayN.Ping0.Reader "$mac/Ping0Reader"
for lib in "$mac"/*.dylib; do
    cmp -s "$lib" "$stock/Contents/MacOS/$(basename "$lib")" || { echo "Unexpected library version in $lib" >&2; exit 1; }
    codesign --verify --strict "$lib" 2>/dev/null || codesign --force --sign - "$lib"
done
for core in "$resources/bin/xray/xray" "$resources/bin/sing_box/sing-box" "$resources/bin/mihomo/mihomo"; do
    codesign --verify --strict "$core"
done
codesign --force --sign - "$app"
codesign --verify --strict --deep --verbose=2 "$app"
echo "Built $app"
