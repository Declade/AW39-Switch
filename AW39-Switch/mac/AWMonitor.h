#pragma once
#import "Views.h"
#import "AWPanel.h"
#ifdef SF_CROSS
// NSProcessInfo.h values for the cross compiler. Native builds use Foundation.
#define NSActivityUserInitiatedAllowingIdleSystemSleep (0x00FFFFFFULL & ~(1ULL << 20))
@interface NSProcessInfo : NSObject
@property(class,readonly) NSProcessInfo *processInfo;
- (id)beginActivityWithOptions:(unsigned long long)options reason:(NSString *)reason;
- (void)endActivity:(id)activity;
@end
@interface NSEvent (AWKeys)
+ (NSEventModifierFlags)modifierFlags;
+ (NSUInteger)pressedMouseButtons;
@end
@interface NSString (AWDisplay)
- (BOOL)containsString:(NSString *)part;
@end
extern unsigned int CGDisplayVendorNumber(CGDirectDisplayID);
extern unsigned int CGDisplayModelNumber(CGDirectDisplayID);
extern CGRect CGDisplayBounds(CGDirectDisplayID);
extern int CGWarpMouseCursorPosition(CGPoint);
extern NSString * const NSWorkspaceDidWakeNotification;
extern NSString * const NSWorkspaceScreensDidWakeNotification;
extern NSString * const NSWorkspaceSessionDidBecomeActiveNotification;
typedef NSUInteger NSApplicationTerminateReply;
enum { NSTerminateCancel=0, NSTerminateNow=1, NSTerminateLater=2 };
@interface NSUserDefaults : NSObject
@property(class,readonly) NSUserDefaults *standardUserDefaults;
- (NSInteger)integerForKey:(NSString *)key;
- (void)setInteger:(NSInteger)value forKey:(NSString *)key;
@end
@interface NSApplication (AWTermination)
- (void)replyToApplicationShouldTerminate:(BOOL)terminate;
@end
@interface NSView (AWScale)
- (void)setBoundsSize:(NSSize)size;
- (BOOL)isHidden;
@end
#endif

@protocol AWHost <NSObject>
- (void)pauseForMonitor;
- (BOOL)presenting;
- (void)bringControls:(id)sender;
@end

@interface AWMonitor : NSObject
@property(nonatomic,readonly) NSView *sharing;
- (instancetype)initWithRoot:(NSView*)root host:(id<AWHost>)host;
- (void)layout;
- (void)showSharing:(id)sender;
- (void)showMonitor:(id)sender;
- (void)start;
- (void)screenChanged;
- (void)suspendPointer;
- (void)resumePointer;
- (BOOL)changing;
- (void)attachMenu:(NSMenu*)menu;
- (void)shortcut:(int)slot;
- (NSApplicationTerminateReply)prepareToQuit;
- (void)stop;
@end
