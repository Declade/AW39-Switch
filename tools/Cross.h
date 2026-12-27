#pragma once
// Minimal ABI declarations for cross-building on a non-Mac host.
// The standard Mac build uses Apple's public framework headers instead.
#include <stddef.h>
#include <stdint.h>
#include <stdbool.h>
#include <sys/types.h>
#include <dispatch/dispatch.h>
#import <objc/NSObject.h>
#define MIN(a,b) ((a)<(b)?(a):(b))
#define MAX(a,b) ((a)>(b)?(a):(b))
typedef double CGFloat;
typedef long NSInteger;
typedef NSInteger NSComparisonResult;
typedef unsigned long NSUInteger;
typedef struct CGPoint {CGFloat x,y;} CGPoint, NSPoint;
typedef struct CGSize {CGFloat width,height;} CGSize, NSSize;
typedef struct CGRect {CGPoint origin; CGSize size;} CGRect, NSRect;
#define NSMakeRect(x,y,w,h) ((NSRect){{(x),(y)},{(w),(h)}})
#define NSMakeSize(w,h) ((NSSize){(w),(h)})
#define NSMakePoint(x,y) ((NSPoint){(x),(y)})
#define NSZeroRect NSMakeRect(0,0,0,0)
#define NSZeroPoint NSMakePoint(0,0)
#define CGRectMake NSMakeRect
typedef struct CGImage *CGImageRef;
typedef struct CGContext *CGContextRef;
typedef struct CGColor *CGColorRef;
typedef const struct __CFArray *CFArrayRef;
typedef const struct __CFDictionary *CFDictionaryRef;
typedef const void *CFTypeRef;
typedef struct opaqueCMSampleBuffer *CMSampleBufferRef;
typedef struct __CVBuffer *CVPixelBufferRef;
typedef struct {int64_t value; int32_t timescale; uint32_t flags; int64_t epoch;} CMTime;
typedef unsigned int CGDirectDisplayID, CGWindowID;
typedef long SCStreamOutputType;
typedef long NSWindowStyleMask, NSWindowLevel, NSControlStateValue;
typedef double NSFontWeight;
typedef unsigned long NSEventModifierFlags;
typedef unsigned long NSAutoresizingMaskOptions;
extern void CGContextDrawImage(CGContextRef,CGRect,CGImageRef);
extern void CGContextSetInterpolationQuality(CGContextRef,int);
extern size_t CGImageGetWidth(CGImageRef), CGImageGetHeight(CGImageRef);
extern CGImageRef CGImageCreateWithImageInRect(CGImageRef,CGRect);
extern void CGImageRelease(CGImageRef);
extern CGImageRef CGImageRetain(CGImageRef);
extern uint8_t CGRectMakeWithDictionaryRepresentation(CFDictionaryRef,CGRect *);
extern CFArrayRef CMSampleBufferGetSampleAttachmentsArray(CMSampleBufferRef,uint8_t);
extern CVPixelBufferRef CMSampleBufferGetImageBuffer(CMSampleBufferRef);
extern CMTime CMTimeMake(int64_t,int32_t);
extern size_t CVPixelBufferGetWidth(CVPixelBufferRef), CVPixelBufferGetHeight(CVPixelBufferRef);
extern void NSRectFill(NSRect);
extern const NSFontWeight NSFontWeightRegular, NSFontWeightMedium, NSFontWeightSemibold, NSFontWeightBold;
enum {
 NSWindowStyleMaskTitled=1,NSWindowStyleMaskClosable=2,NSWindowStyleMaskMiniaturizable=4,
 NSWindowStyleMaskResizable=8,NSWindowStyleMaskBorderless=0,NSBackingStoreBuffered=2,
 NSApplicationActivationPolicyRegular=0,NSControlStateValueOn=1,NSControlStateValueOff=0,
 NSWindowCollectionBehaviorCanJoinAllSpaces=1,NSWindowCollectionBehaviorIgnoresCycle=64,
 NSWindowCollectionBehaviorFullScreenAuxiliary=256,NSStatusWindowLevel=25,
 NSWindowCollectionBehaviorFullScreenNone=512,NSWindowTitleHidden=1,
 NSControlSizeLarge=3,NSBezelStyleRounded=1,NSVariableStatusItemLength=-1,
 NSImageLeft=2,NSImageOnly=1,NSLineBreakByTruncatingTail=4,
 NSTextAlignmentCenter=2,NSTextAlignmentRight=1,
 NSViewWidthSizable=2,NSViewHeightSizable=16,
 NSEventModifierFlagOption=1<<19,NSEventModifierFlagCommand=1<<20,
 NSEventModifierFlagShift=1<<17,NSEventModifierFlagControl=1<<18,
 NSAlertFirstButtonReturn=1000,kCGInterpolationHigh=3,
 SCFrameStatusComplete=0,SCFrameStatusIdle=1,SCFrameStatusBlank=2,SCFrameStatusSuspended=3,
 SCFrameStatusStarted=4,SCFrameStatusStopped=5,SCStreamOutputTypeScreen=0,kCVPixelFormatType_32BGRA=0x42475241
};
@class NSString, NSArray, NSDictionary, NSMenu, NSWindow, NSView, NSFont, NSEvent, NSScreen, NSColor, NSImage, NSMenuItem, NSButton, CALayer, NSApplication;
@protocol NSApplicationDelegate <NSObject>
@end
@protocol NSWindowDelegate <NSObject>
@end
@protocol SCStreamOutput <NSObject>
@end
@protocol SCStreamDelegate <NSObject>
@end
@protocol NSFastEnumeration
@end
@interface NSString : NSObject
@property(readonly) NSUInteger length;
+(instancetype)stringWithFormat:(NSString*)format,... __attribute__((format(__NSString__,1,2)));
-(NSString*)stringByAppendingString:(NSString*)suffix;
-(NSString*)substringToIndex:(NSUInteger)end;
-(NSString*)stringByReplacingOccurrencesOfString:(NSString*)s withString:(NSString*)r;
-(BOOL)isEqualToString:(NSString*)s;
-(NSInteger)localizedCaseInsensitiveCompare:(NSString*)s;
@end
@interface NSNumber : NSObject
+(instancetype)numberWithInteger:(NSInteger)v;
+(instancetype)numberWithInt:(int)v;
@property(readonly) NSInteger integerValue;
@property(readonly) double doubleValue;
@property(readonly) unsigned int unsignedIntValue;
@end
@interface NSArray<__covariant T> : NSObject<NSFastEnumeration>
+(instancetype)array;
+(instancetype)arrayWithObjects:(const id[])objects count:(NSUInteger)n;
@property(readonly) NSUInteger count;
@property(readonly) T firstObject;
-(T)objectAtIndexedSubscript:(NSUInteger)i;
-(NSArray*)sortedArrayUsingComparator:(NSInteger(^)(T,T))block;
-(NSUInteger)countByEnumeratingWithState:(void*)state objects:(id __unsafe_unretained *)objs count:(NSUInteger)count;
@end
@interface NSMutableArray<T> : NSArray<T>
+(instancetype)array;
-(void)addObject:(T)obj;
@end
@interface NSDictionary<__covariant K,__covariant V> : NSObject
+(instancetype)dictionaryWithObjects:(const id[])objects forKeys:(const id[])keys count:(NSUInteger)n;
-(V)objectForKeyedSubscript:(K)k;
@end
@interface NSError : NSObject
@property(readonly) NSString* localizedDescription;
@end
@interface NSBundle : NSObject
@property(class,readonly) NSBundle *mainBundle;
-(NSString*)pathForResource:(NSString*)name ofType:(NSString*)type;
@end
@interface NSNotification : NSObject
@property(readonly) id object;
@end
@interface NSNotificationCenter : NSObject
-(void)addObserver:(id)o selector:(SEL)s name:(NSString*)name object:(id)obj;
@end
@interface NSWorkspace : NSObject
@property(class,readonly) NSWorkspace *sharedWorkspace;
@property(readonly) NSNotificationCenter *notificationCenter;
@end
extern NSString * const NSWorkspaceWillSleepNotification, * const NSWorkspaceSessionDidResignActiveNotification, *const NSWorkspaceScreensDidSleepNotification;
@interface NSColor : NSObject
+(NSColor*)colorWithSRGBRed:(CGFloat)r green:(CGFloat)g blue:(CGFloat)b alpha:(CGFloat)a;
-(NSColor*)colorWithAlphaComponent:(CGFloat)a;
+(NSColor*)labelColor; +(NSColor*)secondaryLabelColor; +(NSColor*)tertiaryLabelColor;
+(NSColor*)windowBackgroundColor; +(NSColor*)controlBackgroundColor; +(NSColor*)separatorColor;
+(NSColor*)whiteColor; +(NSColor*)blackColor; +(NSColor*)clearColor;
+(NSColor*)systemBlueColor; +(NSColor*)systemOrangeColor; +(NSColor*)systemGreenColor;
@property(readonly) CGColorRef CGColor;
-(void)setFill;
-(void)setStroke;
@end
@interface NSFont : NSObject
+(NSFont*)systemFontOfSize:(CGFloat)sz weight:(NSFontWeight)weight;
+(NSFont*)monospacedDigitSystemFontOfSize:(CGFloat)sz weight:(NSFontWeight)weight;
@end
@interface NSImage : NSObject
+(instancetype)imageWithSystemSymbolName:(NSString*)name accessibilityDescription:(NSString*)text;
-(instancetype)initWithContentsOfFile:(NSString*)path;
-(CGImageRef)CGImageForProposedRect:(NSRect*)r context:(id)context hints:(NSDictionary*)h;
@end
@interface NSGraphicsContext : NSObject
@property(class,readonly) NSGraphicsContext *currentContext;
@property(readonly) CGContextRef CGContext;
+(void)saveGraphicsState;
+(void)restoreGraphicsState;
@end
@interface NSBezierPath : NSObject
+(instancetype)bezierPathWithRoundedRect:(NSRect)r xRadius:(CGFloat)x yRadius:(CGFloat)y;
+(instancetype)bezierPathWithRect:(NSRect)r;
@property CGFloat lineWidth;
-(void)addClip; -(void)fill; -(void)stroke;
@end
@interface CALayer : NSObject
+(instancetype)layer;
@property(strong) id contents;
@property CGColorRef backgroundColor;
@property(copy) NSString *contentsGravity;
@property CGRect frame;
@property CGFloat cornerRadius;
@property BOOL masksToBounds;
-(void)addSublayer:(CALayer*)l;
@end
extern NSString * const kCAGravityResizeAspect;
@interface CATransaction : NSObject
+(void)begin; +(void)setDisableActions:(BOOL)b; +(void)commit; +(void)flush;
@end
@interface NSView : NSObject
-(instancetype)initWithFrame:(NSRect)r;
@property NSRect frame;
@property(readonly) NSRect bounds;
@property(readonly) NSWindow *window;
@property(readonly) NSView *superview;
@property(copy) NSString *toolTip;
@property BOOL wantsLayer, needsDisplay, hidden;
@property(strong) CALayer *layer;
@property NSAutoresizingMaskOptions autoresizingMask;
-(void)addSubview:(NSView*)child;
-(NSPoint)convertPoint:(NSPoint)p fromView:(NSView*)view;
-(void)layout; -(void)displayIfNeeded; -(void)display;
-(void)keyDown:(NSEvent*)e;
-(void)setAccessibilityLabel:(NSString*)s;
@end
@interface NSImageView : NSView
@property(strong) NSImage *image;
@property(strong) NSColor *contentTintColor;
@end
@interface NSControl : NSView
@property NSInteger tag, controlSize, alignment, lineBreakMode;
@property(getter=isEnabled) BOOL enabled;
@property(strong) NSFont *font;
@property(copy) NSString *stringValue;
@property(weak) id target;
@property SEL action;
@end
@interface NSTextField : NSControl
+(instancetype)labelWithString:(NSString*)s;
+(instancetype)wrappingLabelWithString:(NSString*)s;
@property(strong) NSColor *textColor;
@property NSInteger maximumNumberOfLines;
@end
@interface NSButton : NSControl
+(instancetype)buttonWithTitle:(NSString*)s target:(id)t action:(SEL)a;
+(instancetype)checkboxWithTitle:(NSString*)s target:(id)t action:(SEL)a;
@property NSInteger bezelStyle, imagePosition;
@property NSControlStateValue state;
@property(copy) NSString *title, *keyEquivalent;
@property(strong) NSColor *bezelColor, *contentTintColor;
@property(strong) NSImage *image;
@end
@interface NSSegmentedControl : NSControl
+(instancetype)segmentedControlWithLabels:(NSArray<NSString*>*)titles trackingMode:(NSUInteger)mode target:(id)t action:(SEL)a;
@property NSInteger selectedSegment;
-(void)setWidth:(CGFloat)width forSegment:(NSInteger)i;
-(void)setEnabled:(BOOL)b forSegment:(NSInteger)i;
-(void)setToolTip:(NSString*)s forSegment:(NSInteger)i;
@end
#define NSSegmentSwitchTrackingSelectOne 0
@interface NSEvent : NSObject
@property(readonly) NSPoint locationInWindow;
@property(readonly) unsigned short keyCode;
@property(readonly) NSEventModifierFlags modifierFlags;
@property(class,readonly) NSPoint mouseLocation;
@end
@interface NSScreen : NSObject
@property(class,readonly) NSArray<NSScreen*>*screens;
@property(class,readonly) NSScreen *mainScreen;
@property(readonly) NSRect visibleFrame,frame;
@property(readonly) NSString *localizedName;
@property(readonly) CGFloat backingScaleFactor;
@property(readonly) NSDictionary *deviceDescription;
@end
@interface NSWindow : NSObject
-(instancetype)initWithContentRect:(NSRect)r styleMask:(NSWindowStyleMask)style backing:(NSUInteger)backing defer:(BOOL)d;
@property(copy) NSString *title;
@property(strong) NSView *contentView;
@property(strong) NSColor *backgroundColor;
@property(weak) id<NSWindowDelegate> delegate;
@property BOOL releasedWhenClosed, opaque, hasShadow, ignoresMouseEvents, titlebarAppearsTransparent;
@property NSSize contentAspectRatio, contentMinSize;
@property NSInteger level, titleVisibility;
@property NSUInteger collectionBehavior;
@property(readonly) NSScreen *screen;
@property(readonly) NSRect frame;
-(void)center;
-(void)makeKeyAndOrderFront:(id)sender;
-(void)orderBack:(id)sender;
-(void)orderOut:(id)sender;
-(void)orderFrontRegardless;
-(void)setFrame:(NSRect)r display:(BOOL)b;
-(void)setFrameOrigin:(NSPoint)p;
-(BOOL)makeFirstResponder:(id)r;
-(void)close;
@end
@interface NSMenuItem : NSObject
+(instancetype)separatorItem;
-(instancetype)initWithTitle:(NSString*)s action:(SEL)a keyEquivalent:(NSString*)k;
@property(copy) NSString *title;
@property(strong) NSMenu *submenu;
@property(strong) NSImage *image;
@property(strong) id representedObject;
@property(getter=isEnabled) BOOL enabled;
@property(weak) id target;
@property NSEventModifierFlags keyEquivalentModifierMask;
@property NSInteger tag;
@end
@interface NSMenu : NSObject
-(instancetype)initWithTitle:(NSString*)title;
-(void)addItem:(NSMenuItem*)item;
@property BOOL autoenablesItems;
-(BOOL)popUpMenuPositioningItem:(NSMenuItem*)i atLocation:(NSPoint)p inView:(NSView*)view;
@end
@interface NSStatusItem : NSObject
@property(strong) NSMenu *menu;
@property(readonly) NSButton *button;
@end
@interface NSStatusBar : NSObject
@property(class,readonly) NSStatusBar *systemStatusBar;
-(NSStatusItem*)statusItemWithLength:(CGFloat)length;
@end
@interface NSApplication : NSObject
@property(class,readonly) NSApplication *sharedApplication;
@property(weak) id<NSApplicationDelegate> delegate;
@property(strong) NSMenu *mainMenu;
@property(readonly) NSEvent *currentEvent;
@property(readonly) NSImage *applicationIconImage;
-(BOOL)setActivationPolicy:(NSInteger)p;
-(void)run;
-(void)activate;
-(void)activateIgnoringOtherApps:(BOOL)b;
-(void)terminate:(id)sender;
@end
#define NSApp [NSApplication sharedApplication]
@interface NSAlert : NSObject
@property(copy) NSString *messageText,*informativeText;
-(NSButton*)addButtonWithTitle:(NSString*)s;
-(NSInteger)runModal;
@end
extern int32_t VTCreateCGImageFromCVPixelBuffer(CVPixelBufferRef, CFDictionaryRef, CGImageRef*);
@interface NSValue : NSObject
@property(readonly) NSRect rectValue;
@end
@interface SCRunningApplication : NSObject
@property(readonly) pid_t processID;
@property(readonly) NSString *applicationName,*bundleIdentifier;
@end
@interface SCWindow : NSObject
@property(readonly) CGWindowID windowID;
@property(readonly) NSInteger windowLayer;
@property(readonly) CGRect frame;
@property(readonly) NSString *title;
@property(readonly) SCRunningApplication *owningApplication;
@end
@interface SCDisplay : NSObject
@property(readonly) CGDirectDisplayID displayID;
@property(readonly) NSInteger width,height;
@end
@interface SCShareableContent : NSObject
+(void)getShareableContentExcludingDesktopWindows:(BOOL)exclude onScreenWindowsOnly:(BOOL)only completionHandler:(void(^)(SCShareableContent*,NSError*))handler;
@property(readonly) NSArray<SCWindow*> *windows;
@property(readonly) NSArray<SCDisplay*> *displays;
@property(readonly) NSArray<SCRunningApplication*> *applications;
@end
@interface SCContentFilter : NSObject
-(instancetype)initWithDesktopIndependentWindow:(SCWindow*)window;
-(instancetype)initWithDisplay:(SCDisplay*)display excludingApplications:(NSArray*)apps exceptingWindows:(NSArray*)windows;
@property(readonly) CGRect contentRect;
@property(readonly) float pointPixelScale;
@end
@interface SCStreamConfiguration : NSObject
@property NSUInteger width,height,queueDepth;
@property uint32_t pixelFormat;
@property CMTime minimumFrameInterval;
@property BOOL showsCursor, capturesAudio, scalesToFit, preservesAspectRatio, ignoreShadowsSingleWindow;
@end
@interface SCStream : NSObject
-(instancetype)initWithFilter:(SCContentFilter*)f configuration:(SCStreamConfiguration*)c delegate:(id<SCStreamDelegate>)d;
-(BOOL)addStreamOutput:(id<SCStreamOutput>)o type:(SCStreamOutputType)t sampleHandlerQueue:(dispatch_queue_t)q error:(NSError**)e;
-(void)startCaptureWithCompletionHandler:(void(^)(NSError*))h;
-(void)stopCaptureWithCompletionHandler:(void(^)(NSError*))h;
@end
extern NSString * const SCStreamFrameInfoStatus, * const SCStreamFrameInfoContentRect;
extern NSString * const SCStreamFrameInfoScaleFactor, * const SCStreamFrameInfoContentScale;
typedef int32_t OSStatus;
typedef uint32_t UInt32;
typedef struct OpaqueEventHandlerCallRef *EventHandlerCallRef;
typedef struct OpaqueEventTargetRef *EventTargetRef;
typedef struct OpaqueEventRef *EventRef;
typedef struct OpaqueEventHotKeyRef *EventHotKeyRef;
typedef struct OpaqueEventHandlerRef *EventHandlerRef;
typedef struct {UInt32 signature,id;} EventHotKeyID;
typedef struct {UInt32 eventClass,eventKind;} EventTypeSpec;
typedef OSStatus (*EventHandlerUPP)(EventHandlerCallRef,EventRef,void*);
extern EventTargetRef GetApplicationEventTarget(void);
extern OSStatus InstallEventHandler(EventTargetRef,EventHandlerUPP,UInt32,const EventTypeSpec*,void*,EventHandlerRef*);
extern OSStatus GetEventParameter(EventRef,UInt32,UInt32,UInt32*,UInt32,UInt32*,void*);
extern OSStatus RegisterEventHotKey(UInt32,UInt32,EventHotKeyID,EventTargetRef,UInt32,EventHotKeyRef*);
extern OSStatus UnregisterEventHotKey(EventHotKeyRef);
enum {kEventClassKeyboard='keyb', kEventHotKeyPressed=5, kEventParamDirectObject='----',
      typeEventHotKeyID='hkid', noErr=0, eventNotHandledErr=-9874,
      cmdKey=256, optionKey=2048, controlKey=4096, kVK_ANSI_B=11, kVK_ANSI_F=3};
