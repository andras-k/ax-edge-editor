#!/usr/bin/env bash
# Wraps the output of `dotnet publish -r osx-arm64|osx-x64 --self-contained` into "AX Edge Editor.app".
# Usage: tools/macos/make-app.sh <publish folder> <version> <output .app>
# The bundle is signed ad hoc only (no Apple Developer ID, not notarized): macOS asks once before the first start.
set -euo pipefail

publish="$1"
version="$2"
app="$3"

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$publish"/. "$app/Contents/MacOS/"
# the Windows builds of the MIDI library and debug symbols are not needed
rm -f "$app"/Contents/MacOS/Melanchall_DryWetMidi_Native*.dll "$app"/Contents/MacOS/*.pdb

# Finder / Dock icon from the 1024 px drawing (tools/icon/make-icon.py)
iconset="$(mktemp -d)/AppIcon.iconset"
mkdir -p "$iconset"
source_icon="$(dirname "$0")/../icon/app-icon-1024.png"
for size in 16 32 128 256 512; do
  sips -z $size $size "$source_icon" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) "$source_icon" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/AppIcon.icns"
rm -rf "$(dirname "$iconset")"

cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>AX Edge Editor</string>
  <key>CFBundleDisplayName</key><string>AX Edge Editor</string>
  <key>CFBundleIdentifier</key><string>io.github.andras-k.ax-edge-editor</string>
  <key>CFBundleExecutable</key><string>AxEdgeEditor.App</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleDevelopmentRegion</key><string>en</string>
  <key>CFBundleLocalizations</key><array><string>en</string><string>cs</string></array>
  <key>LSApplicationCategoryType</key><string>public.app-category.music</string>
  <key>NSHumanReadableCopyright</key><string>© 2026 Kryštof Andráš · MIT License</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleVersion</key><string>${version}</string>
  <key>CFBundleShortVersionString</key><string>${version}</string>
  <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSPrincipalClass</key><string>NSApplication</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF

# Apple Silicon runs only signed code, and the bundle signature wants every file in Contents/MacOS signed too
# (managed .dll files get theirs in extended attributes, which `ditto` keeps when zipping): files first, then the
# bundle (which covers the main executable), ad hoc ("-").
find "$app/Contents/MacOS" -type f ! -name AxEdgeEditor.App -exec codesign --force --sign - {} \;
codesign --force --sign - "$app"
codesign --verify --verbose "$app"
