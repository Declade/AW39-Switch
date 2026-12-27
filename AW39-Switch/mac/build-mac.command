#!/bin/bash
# Native build with Apple's local SDK. No packages are installed or fetched.
set -euo pipefail
cd "$(dirname "$0")"
if [[ -f AWPanel.c ]]; then cd ../..; fi
if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find clang >/dev/null 2>&1; then
    echo "Install Apple Command Line Tools for Xcode to build the included source."
    exit 1
fi
CODE="AW39-Switch/mac"
mkdir -p "$PWD/dist"
BUILD="$(mktemp -d "$PWD/dist/aw39.XXXXXXXX")"
APP="$BUILD/AW39 Switch.app"
BIN="$APP/Contents/MacOS/AW39Switch"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$CODE/Info.plist" "$APP/Contents/"
cp Resources/Desktop.png "$CODE/AW39.icns" "$APP/Contents/Resources/"
xcrun --sdk macosx clang -O2 -Wall -Wextra -Werror -mmacosx-version-min=14.0 \
    Tests/FrameTests.c src/Frame.c -o "$BUILD/frame-tests"
"$BUILD/frame-tests"
xcrun --sdk macosx clang -O2 -Wall -Wextra -Werror -mmacosx-version-min=14.0 \
    "$CODE/AWPanel.c" "$CODE/AWPanelTests.c" -o "$BUILD/panel-tests"
"$BUILD/panel-tests"
xcrun --sdk macosx clang -O2 -Wall -Wextra -Werror -mmacosx-version-min=14.0 \
    "$CODE/AWPanel.c" "$CODE/AWDeviceTests.c" -o "$BUILD/transport-tests"
"$BUILD/transport-tests"
xcrun --sdk macosx clang -mmacosx-version-min=14.0 -O2 -Wall -Wextra -Wno-unused-parameter \
    -fobjc-arc -fblocks -Isrc -I"$CODE" "$CODE/ShareMain.m" "$CODE/AWMonitor.m" \
    "$CODE/AWPanel.c" "$CODE/AWDevice.c" src/Frame.c src/Views.m src/Capture.m \
    -framework AppKit -framework Foundation -framework QuartzCore -framework Carbon \
    -framework ScreenCaptureKit -framework VideoToolbox -framework CoreGraphics \
    -framework CoreMedia -framework CoreVideo -o "$BIN"
codesign --force --sign - --timestamp=none "$APP"
codesign --verify --strict --verbose=2 "$APP"
echo "Checking both tabs and the audience window with the built-in sample…"
"$BIN" --smoke-test
echo "Built and checked $APP"
open -R "$APP"
