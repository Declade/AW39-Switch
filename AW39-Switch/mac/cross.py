"""Cross-build for local testing, using Zig's Darwin driver and rcodesign.
On macOS prefer build-mac.command, which uses the installed Apple SDK.
"""
from pathlib import Path
import os, shutil, subprocess

ROOT = Path(__file__).resolve().parents[2]
os.chdir(ROOT)
build = Path(".build")
zig = os.environ.get("ZIG", str(build / "tools/ziglang/zig.exe"))
sign = os.environ.get("RCODESIGN") or str(next((build/"sign").rglob("rcodesign.exe")))
code = Path("AW39-Switch/mac")
stage = Path("AW39-Switch/.build/mac")
out = stage/"AW39 Switch.app"
binary = out/"Contents/MacOS/AW39Switch"
res = out/"Contents/Resources"
stubs = stage/"stubs"
for folder in [stubs, res, binary.parent]:
    folder.mkdir(exist_ok=True, parents=True)

def run(*args):
    subprocess.run([str(x) for x in args], check=True)

# Link to system frameworks by install name. No Mac libraries are redistributed.
def stub(name, symbols="", classes="", path=None):
    if not path:
        path = f"/System/Library/Frameworks/{name}.framework/Versions/{'C' if name in ['AppKit','Foundation'] else 'A'}/{name}"
    exports = ["_" + s for s in symbols.split()]
    for cls in classes.split():
        exports.extend(["_OBJC_CLASS_$_"+cls,"_OBJC_METACLASS_$_"+cls])
    syms = ", ".join("'"+s+"'" for s in exports)
    (stubs/f"lib{name}.tbd").write_text(f"""--- !tapi-tbd
tbd-version: 4
targets: [ arm64-macos, x86_64-macos ]
install-name: '{path}'
current-version: 1
compatibility-version: 1
exports:
  - targets: [ arm64-macos, x86_64-macos ]
    symbols: [ {syms} ]
...
""",encoding="ascii")
    libs.append("-l"+name)

libs = []
stub("objc", """_objc_empty_cache objc_alloc objc_alloc_init objc_autoreleasePoolPop objc_autoreleasePoolPush
     objc_autoreleaseReturnValue objc_destroyWeak objc_enumerationMutation objc_loadWeakRetained
     objc_msgSend objc_msgSendSuper2 objc_msgSend_stret objc_msgSendSuper2_stret objc_release objc_retain
     objc_retainAutorelease objc_retainAutoreleaseReturnValue objc_retainAutoreleasedReturnValue objc_retainBlock
     objc_storeStrong objc_storeWeak objc_initWeak objc_copyWeak objc_sync_enter objc_sync_exit
     objc_unsafeClaimAutoreleasedReturnValue objc_opt_class objc_opt_isKindOfClass""", "NSObject",
     path="/usr/lib/libobjc.A.dylib")
stub("CoreFoundation","__CFConstantStringClassReference")
stub("Foundation",classes="NSArray NSBundle NSDictionary NSString NSValue NSNumber NSUserDefaults NSProcessInfo")
stub("AppKit", """NSFontWeightBold NSFontWeightMedium NSFontWeightRegular NSFontWeightSemibold NSRectFill
     NSWorkspaceScreensDidSleepNotification NSWorkspaceSessionDidResignActiveNotification NSWorkspaceWillSleepNotification
     NSWorkspaceDidWakeNotification NSWorkspaceScreensDidWakeNotification NSWorkspaceSessionDidBecomeActiveNotification""",
     """NSAlert NSApplication NSBezierPath NSButton NSColor NSEvent NSFont NSGraphicsContext NSImage NSImageView
     NSMenu NSMenuItem NSScreen NSSegmentedControl NSStatusBar NSTextField NSView NSWindow NSWorkspace""")
stub("QuartzCore","kCAGravityResizeAspect","CALayer CATransaction")
stub("CoreGraphics","""CGDisplayVendorNumber CGDisplayModelNumber CGDisplayBounds CGWarpMouseCursorPosition
     CGContextDrawImage CGContextSetInterpolationQuality CGImageCreateWithImageInRect
     CGImageGetHeight CGImageGetWidth CGImageRelease CGRectMakeWithDictionaryRepresentation""")
stub("ScreenCaptureKit","""SCStreamFrameInfoContentRect SCStreamFrameInfoContentScale
     SCStreamFrameInfoScaleFactor SCStreamFrameInfoStatus""",
     "SCContentFilter SCShareableContent SCStream SCStreamConfiguration SCWindow")
stub("CoreMedia","CMSampleBufferGetImageBuffer CMSampleBufferGetSampleAttachmentsArray CMTimeMake")
stub("VideoToolbox","VTCreateCGImageFromCVPixelBuffer")
stub("Carbon","GetApplicationEventTarget GetEventParameter InstallEventHandler RegisterEventHotKey UnregisterEventHotKey")
slices = []
for cpu in ["aarch64","x86_64"]:
    path = stage / f"AW39Switch-{cpu}"
    slices.append(path)
    run(zig, "cc", "-target",cpu+"-macos.14.0","-DSF_CROSS","-Wall","-Wextra","-Werror",
        "-Wno-unused-parameter","-fobjc-arc","-fblocks","-O2","-g0","-s","-Wl,-headerpad,0x1000",
        "-Isrc", "-I"+str(code), code/"ShareMain.m",code/"AWMonitor.m",code/"AWDevice.c",code/"AWPanel.c",
        "src/Views.m","src/Capture.m","src/Frame.c","-L"+str(stubs),*libs,"-o",path)
run(sign, "macho-universal-create", "-o", binary, *slices)
shutil.copyfile(code/"Info.plist",out/"Contents/Info.plist")
for asset in [Path("Resources/Desktop.png"),code/"AW39.icns"]:
    shutil.copyfile(asset,res/asset.name)
run(sign,"sign",out)
run(os.sys.executable,code/"verify.py")
