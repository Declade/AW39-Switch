#pragma once
#import "Platform.h"

NSColor *SFBlue(void);
NSColor *SFInk(void);
NSTextField *SFText(NSView *inView, NSString *label, CGFloat size, NSFontWeight weight);
NSButton *SFButton(NSView *parent, NSString *title, id owner, SEL action);
void SFSymbol(NSButton *button, NSString *name);
void SFPlace(NSView *v, CGFloat left, CGFloat top, CGFloat w, CGFloat h);
id SFCrop(id image, SFSize sourceSize, SFRect frame);

@interface SFCard : NSView
@end
@interface SFGuide : NSView
@property(nonatomic) BOOL paused;
@end
@interface SFMonitor : NSView
- (void)show:(id)image;
@end
@protocol SFEditor <NSObject>
- (void)edit:(SFSelection)selection commit:(BOOL)commit;
@end
@interface SFStage : NSView
@property(nonatomic,weak) id<SFEditor> editor;
@property(nonatomic) SFSize logical;
@property(nonatomic) SFSelection selection;
@property(nonatomic,strong) id picture;
- (void)cancelDrag;
@end
