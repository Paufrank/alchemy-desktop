#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
MAC_SRC="$ROOT_DIR/src/Platform/macOS"
APP_NAME="Alchemy Desktop.app"
APP_DIR="$ROOT_DIR/$APP_NAME"
DMG_OUT="$ROOT_DIR/AlchemyDesktop-macOS-arm64.dmg"
BUILD_TMP="$ROOT_DIR/build_macos_tmp"

echo "=== [1/7] Publishing .NET 8 NativeAOT shared library (osx-arm64) ==="
dotnet publish "$ROOT_DIR/src/Core/AlchemyCore.NativeAot.csproj" -c Release -r osx-arm64

PUB_DIR="$ROOT_DIR/src/Core/bin/Release/net8.0/osx-arm64/publish"
DYLIB_SRC=""
if [[ -f "$PUB_DIR/AlchemyCore.dylib" ]]; then
  DYLIB_SRC="$PUB_DIR/AlchemyCore.dylib"
elif [[ -f "$PUB_DIR/libAlchemyCore.dylib" ]]; then
  DYLIB_SRC="$PUB_DIR/libAlchemyCore.dylib"
else
  echo "ERROR: Published NativeAOT dylib not found in $PUB_DIR" >&2
  ls -la "$PUB_DIR" >&2 || true
  exit 1
fi

echo "=== [2/7] Assembling $APP_NAME bundle structure ==="
rm -rf "$APP_DIR" "$BUILD_TMP" "$DMG_OUT"
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Frameworks" "$APP_DIR/Contents/Resources" "$BUILD_TMP"

cp "$MAC_SRC/Info.plist" "$APP_DIR/Contents/Info.plist"
cp "$DYLIB_SRC" "$APP_DIR/Contents/Frameworks/libAlchemyCore.dylib"
install_name_tool -id "@executable_path/../Frameworks/libAlchemyCore.dylib" \
  "$APP_DIR/Contents/Frameworks/libAlchemyCore.dylib"

echo "=== [3/7] Compiling Metal shaders (Shaders.metal -> default.metallib) ==="
cp "$MAC_SRC/Shaders.metal" "$APP_DIR/Contents/Resources/Shaders.metal"
if xcrun -sdk macosx metal -c "$MAC_SRC/Shaders.metal" -o "$BUILD_TMP/Shaders.air" && \
   xcrun -sdk macosx metallib "$BUILD_TMP/Shaders.air" -o "$APP_DIR/Contents/Resources/default.metallib"; then
  echo "Compiled default.metallib cleanly."
else
  echo "WARNING: xcrun metal toolchain unavailable; runtime will compile bundled Shaders.metal."
fi

echo "=== [4/7] Generating multi-resolution Alchemy Orb AppIcon.icns ==="
ICONSET_DIR="$BUILD_TMP/AppIcon.iconset"
mkdir -p "$ICONSET_DIR"
cat > "$BUILD_TMP/gen_icon.swift" << 'EOF'
import AppKit
import CoreGraphics
import Foundation

func renderOrb(px: Int, to path: String) {
    let rep = NSBitmapImageRep(
        bitmapDataPlanes: nil,
        pixelsWide: px,
        pixelsHigh: px,
        bitsPerSample: 8,
        samplesPerPixel: 4,
        hasAlpha: true,
        isPlanar: false,
        colorSpaceName: .deviceRGB,
        bytesPerRow: px * 4,
        bitsPerPixel: 32
    )!
    NSGraphicsContext.saveGraphicsState()
    let ctx = NSGraphicsContext(bitmapImageRep: rep)!
    NSGraphicsContext.current = ctx
    let cg = ctx.cgContext
    cg.setAllowsAntialiasing(true)
    cg.setShouldAntialias(true)

    let s = CGFloat(px)
    let pad = max(1.0, s * 0.04)
    let d = s - pad * 2.0
    let rect = CGRect(x: pad, y: pad, width: d, height: d)
    let cs = CGColorSpaceCreateDeviceRGB()

    cg.saveGState()
    cg.addEllipse(in: rect)
    cg.clip()

    let sphereGrad = CGGradient(
        colorsSpace: cs,
        colors: [
            CGColor(red: 0.11, green: 0.36, blue: 0.70, alpha: 1.0),
            CGColor(red: 0.024, green: 0.047, blue: 0.11, alpha: 1.0)
        ] as CFArray,
        locations: [0.0, 1.0]
    )!
    cg.drawRadialGradient(
        sphereGrad,
        startCenter: CGPoint(x: s * 0.44, y: s * 0.64),
        startRadius: 0.0,
        endCenter: CGPoint(x: s * 0.50, y: s * 0.50),
        endRadius: d * 0.54,
        options: [.drawsAfterEndLocation]
    )

    let bounceGrad = CGGradient(
        colorsSpace: cs,
        colors: [
            CGColor(red: 0.22, green: 0.84, blue: 1.0, alpha: 0.58),
            CGColor(red: 0.08, green: 0.47, blue: 0.86, alpha: 0.0)
        ] as CFArray,
        locations: [0.0, 1.0]
    )!
    cg.drawRadialGradient(
        bounceGrad,
        startCenter: CGPoint(x: s * 0.50, y: pad + d * 0.26),
        startRadius: 0.0,
        endCenter: CGPoint(x: s * 0.50, y: pad + d * 0.26),
        endRadius: d * 0.38,
        options: []
    )

    cg.saveGState()
    cg.translateBy(x: s * 0.50, y: s * 0.48)
    let strokeW = max(1.3, s * 0.068)
    cg.rotate(by: 0.45)
    cg.setStrokeColor(CGColor(red: 0.32, green: 0.89, blue: 1.0, alpha: 0.94))
    cg.setLineWidth(strokeW)
    cg.strokeEllipse(in: CGRect(x: -d * 0.36, y: -d * 0.17, width: d * 0.72, height: d * 0.34))
    cg.rotate(by: -0.98)
    cg.setStrokeColor(CGColor(red: 1.0, green: 0.73, blue: 0.34, alpha: 0.92))
    cg.setLineWidth(strokeW * 0.90)
    cg.strokeEllipse(in: CGRect(x: -d * 0.35, y: -d * 0.16, width: d * 0.70, height: d * 0.32))
    cg.restoreGState()

    let coreGrad = CGGradient(
        colorsSpace: cs,
        colors: [
            CGColor(red: 1.0, green: 0.99, blue: 0.91, alpha: 1.0),
            CGColor(red: 0.43, green: 0.86, blue: 1.0, alpha: 0.0)
        ] as CFArray,
        locations: [0.0, 1.0]
    )!
    cg.drawRadialGradient(
        coreGrad,
        startCenter: CGPoint(x: s * 0.50, y: s * 0.48),
        startRadius: 0.0,
        endCenter: CGPoint(x: s * 0.50, y: s * 0.48),
        endRadius: max(1.5, d * 0.16),
        options: []
    )

    let specRect = CGRect(x: pad + d * 0.13, y: pad + d * 0.53, width: d * 0.74, height: d * 0.42)
    cg.saveGState()
    cg.addEllipse(in: specRect)
    cg.clip()
    let specGrad = CGGradient(
        colorsSpace: cs,
        colors: [
            CGColor(red: 0.92, green: 0.97, blue: 1.0, alpha: 0.76),
            CGColor(red: 0.47, green: 0.78, blue: 1.0, alpha: 0.03)
        ] as CFArray,
        locations: [0.0, 1.0]
    )!
    cg.drawLinearGradient(
        specGrad,
        start: CGPoint(x: s * 0.5, y: specRect.maxY),
        end: CGPoint(x: s * 0.5, y: specRect.minY),
        options: []
    )
    cg.restoreGState()
    cg.restoreGState()

    cg.setStrokeColor(CGColor(red: 0.52, green: 0.88, blue: 1.0, alpha: 0.85))
    cg.setLineWidth(max(1.0, s * 0.035))
    cg.strokeEllipse(in: rect)

    NSGraphicsContext.restoreGraphicsState()
    let png = rep.representation(using: .png, properties: [:])!
    try! png.write(to: URL(fileURLWithPath: path))
}

let dir = CommandLine.arguments[1]
let specs: [(String, Int)] = [
    ("icon_16x16.png", 16),
    ("icon_16x16@2x.png", 32),
    ("icon_32x32.png", 32),
    ("icon_32x32@2x.png", 64),
    ("icon_128x128.png", 128),
    ("icon_128x128@2x.png", 256),
    ("icon_256x256.png", 256),
    ("icon_256x256@2x.png", 512),
    ("icon_512x512.png", 512),
    ("icon_512x512@2x.png", 1024)
]
for (name, px) in specs {
    renderOrb(px: px, to: dir + "/" + name)
}
EOF
swift "$BUILD_TMP/gen_icon.swift" "$ICONSET_DIR"
iconutil -c icns "$ICONSET_DIR" -o "$APP_DIR/Contents/Resources/AppIcon.icns"

echo "=== [5/7] Compiling native arm64 Swift executable ==="
swiftc \
  -swift-version 5 \
  -O \
  -target arm64-apple-macos13.0 \
  -import-objc-header "$MAC_SRC/AlchemyCoreBridge.h" \
  "$MAC_SRC/AeroCursors.swift" \
  "$MAC_SRC/FrutigerAeroUI.swift" \
  "$MAC_SRC/MacAudioCapture.swift" \
  "$MAC_SRC/MetalRenderer.swift" \
  "$MAC_SRC/DesktopWallpaperHost.swift" \
  "$MAC_SRC/main.swift" \
  -L "$APP_DIR/Contents/Frameworks" \
  -lAlchemyCore \
  -Xlinker -rpath -Xlinker "@executable_path/../Frameworks" \
  -framework AppKit \
  -framework SwiftUI \
  -framework Metal \
  -framework MetalKit \
  -framework CoreAudio \
  -framework AudioToolbox \
  -framework CoreGraphics \
  -framework QuartzCore \
  -framework ServiceManagement \
  -framework ImageIO \
  -framework UniformTypeIdentifiers \
  -o "$APP_DIR/Contents/MacOS/AlchemyDesktop"

echo "=== [6/7] Ad-hoc signing & running headless --self-test ==="
codesign --force --deep --sign - "$APP_DIR"
"$APP_DIR/Contents/MacOS/AlchemyDesktop" --self-test "$ROOT_DIR/selftest_macos.png"
if [[ ! -s "$ROOT_DIR/selftest_macos.png" ]]; then
  echo "ERROR: selftest_macos.png missing or empty" >&2
  exit 1
fi

echo "=== [7/7] Packaging $DMG_OUT ==="
DMG_STAGE="$BUILD_TMP/dmg_stage"
mkdir -p "$DMG_STAGE"
cp -R "$APP_DIR" "$DMG_STAGE/$APP_NAME"
ln -s /Applications "$DMG_STAGE/Applications"
xattr -rc "$DMG_STAGE"

DMG_OK=0
for attempt in 1 2 3 4 5; do
  if hdiutil create -volname "Alchemy Desktop" -srcfolder "$DMG_STAGE" -ov -format UDZO "$DMG_OUT"; then
    DMG_OK=1
    break
  fi
  echo "hdiutil attempt $attempt failed (resource busy?); retrying in 5s..."
  rm -f "$DMG_OUT"
  sleep 5
done

if [[ "$DMG_OK" -ne 1 ]]; then
  echo "ERROR: hdiutil failed after 5 attempts" >&2
  exit 1
fi

shasum -a 256 "$DMG_OUT" | awk '{print toupper($1) "  AlchemyDesktop-macOS-arm64.dmg"}' > "$ROOT_DIR/SHA256SUMS-macos.txt"
cat "$ROOT_DIR/SHA256SUMS-macos.txt"
rm -rf "$BUILD_TMP"
ls -lh "$DMG_OUT" "$ROOT_DIR/selftest_macos.png"
