#pragma once
#ifdef SF_CROSS
#import "../tools/Cross.h"
#else
#import <AppKit/AppKit.h>
#import <VideoToolbox/VideoToolbox.h>
#import <CoreMedia/CoreMedia.h>
#import <CoreVideo/CoreVideo.h>
#import <QuartzCore/QuartzCore.h>
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <Carbon/Carbon.h>
#endif
#include <unistd.h>
#include <math.h>
#include "Frame.h"

static inline SFRect SFBox(NSRect r) {
    return (SFRect){r.origin.x, r.origin.y, r.size.width, r.size.height};
}
static inline NSRect SFNative(SFRect r) { return NSMakeRect(r.x,r.y,r.w,r.h); }
static inline BOOL SFSame(SFRect a, SFRect b) {
    return a.x==b.x && a.y==b.y && a.w==b.w && a.h==b.h;
}
