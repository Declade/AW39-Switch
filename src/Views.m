#import "Views.h"

NSColor *SFBlue(void) {
    return [NSColor colorWithSRGBRed:0.105 green:0.37 blue:0.96 alpha:1];
}
NSColor *SFInk(void) {
    return [NSColor colorWithSRGBRed:0.045 green:0.063 blue:0.115 alpha:1];
}
NSTextField *SFText(NSView *parent, NSString *label, CGFloat size, NSFontWeight weight) {
    NSTextField *f = [NSTextField labelWithString:label];
    f.font = [NSFont systemFontOfSize:size weight:weight];
    f.lineBreakMode = NSLineBreakByTruncatingTail;
    [parent addSubview:f];
    return f;
}
NSButton *SFButton(NSView *parent, NSString *title, id owner, SEL action) {
    NSButton *btn = [NSButton buttonWithTitle:title target:owner action:action];
    btn.bezelStyle = NSBezelStyleRounded;
    btn.controlSize = NSControlSizeLarge;
    [parent addSubview:btn];
    return btn;
}
void SFSymbol(NSButton *button, NSString *name) {
    button.image = [NSImage imageWithSystemSymbolName:name accessibilityDescription:nil];
    button.imagePosition = NSImageLeft;
}
void SFPlace(NSView *v, CGFloat left, CGFloat top, CGFloat w, CGFloat h) {
    v.frame = NSMakeRect(round(left), round(v.superview.bounds.size.height-top-h), round(w), round(h));
}
id SFCrop(id image, SFSize sourceSize, SFRect frame) {
    if (!image) return nil;
    CGImageRef ref = (__bridge CGImageRef)image;
    SFSize px = {CGImageGetWidth(ref), CGImageGetHeight(ref)};
    SFRect r = SFPixels(sourceSize,frame,px);
    if (r.w==px.w && r.h==px.h) return image;
    return (__bridge_transfer id)CGImageCreateWithImageInRect(ref,SFNative(r));
}
static NSBezierPath *rounded(NSRect box, CGFloat radius) {
    return [NSBezierPath bezierPathWithRoundedRect:box xRadius:radius yRadius:radius];
}

@implementation SFCard
- (void)drawRect:(NSRect)dirty {
    NSSize s = self.bounds.size;
    NSBezierPath *p = rounded(NSMakeRect(.5,.5,s.width-1,s.height-1),16);
    [[NSColor controlBackgroundColor] setFill]; [p fill];
    [[NSColor separatorColor] setStroke]; [p stroke];
}
@end

@implementation SFGuide
- (void)drawRect:(NSRect)dirty {
    NSSize s = self.bounds.size;
    NSBezierPath *p = rounded(NSMakeRect(2,2,s.width-4,s.height-4),9);
    p.lineWidth=4;
    [[[NSColor blackColor] colorWithAlphaComponent:.62] setStroke]; [p stroke];
    p.lineWidth=2;
    [(_paused ? [NSColor systemOrangeColor] : [NSColor colorWithSRGBRed:.16 green:.79 blue:1 alpha:1]) setStroke];
    [p stroke];
}
@end

@implementation SFMonitor {
    CALayer *_screen;
    NSTextField *_placeholder;
}
- (instancetype)initWithFrame:(NSRect)frame {
    if ((self = [super initWithFrame:frame])) {
        self.wantsLayer = YES;
        self.layer.backgroundColor = SFInk().CGColor;
        _screen = [CALayer layer];
        _screen.contentsGravity = kCAGravityResizeAspect;
        [self.layer addSublayer:_screen];
        _placeholder = SFText(self,@"Presentation paused",20,NSFontWeightMedium);
        _placeholder.textColor = [NSColor whiteColor];
        _placeholder.alignment = NSTextAlignmentCenter;
    }
    return self;
}
- (void)layout {
    [super layout];
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    _screen.frame = self.bounds;
    [CATransaction commit];
    CGFloat w=self.bounds.size.width;
    _placeholder.font = [NSFont systemFontOfSize:fmin(34,fmax(13,w/38)) weight:NSFontWeightMedium];
    _placeholder.frame = NSMakeRect(0,(self.bounds.size.height-48)/2,w,48);
}
- (void)show:(id)image {
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    _screen.contents = image;
    _placeholder.hidden = (image != nil);
    [CATransaction commit];
}
@end

// Keep the interactive handles in a separate transparent layer. New frames
// only replace a layer's contents, without rasterizing the entire ultrawide
// on the main thread or redrawing the handles thirty times per second.
@interface SFMarks : NSView
@property(nonatomic) SFRect box;
@property(nonatomic) BOOL whole;
@end
@implementation SFMarks
- (NSView*)hitTest:(NSPoint)point { return nil; }
- (void)drawRect:(NSRect)dirty {
    NSSize size=self.bounds.size;
    if (_box.w>0 && _box.h>0) {
        SFRect f=_box;
        if (!_whole) {
            [[[NSColor blackColor] colorWithAlphaComponent:.53] setFill];
            NSRectFill(NSMakeRect(0,0,size.width,f.y));
            NSRectFill(NSMakeRect(0,f.y+f.h,size.width,size.height-f.y-f.h));
            NSRectFill(NSMakeRect(0,f.y,f.x,f.h));
            NSRectFill(NSMakeRect(f.x+f.w,f.y,size.width-f.x-f.w,f.h));
        }
        NSBezierPath *p = [NSBezierPath bezierPathWithRect:SFNative(f)];
        p.lineWidth=3.5; [[NSColor whiteColor] setStroke]; [p stroke];
        p.lineWidth=2; [SFBlue() setStroke]; [p stroke];
        if (!_whole) {
            for (int i=0;i<4;i++) {
                CGFloat x=f.x+((i&1)?f.w:0), y=f.y+((i&2)?f.h:0);
                NSBezierPath *h=rounded(NSMakeRect(x-5,y-5,10,10),3);
                [[NSColor whiteColor] setFill]; [h fill];
                h.lineWidth=1.6; [SFBlue() setStroke]; [h stroke];
            }
        }
    }
}
@end

@implementation SFStage {
    BOOL _dragging;
    int _sx, _sy;
    SFPoint _anchor;
    SFSelection _initial;
    SFMarks *_marks;
    CALayer *_surface;
}
- (instancetype)initWithFrame:(NSRect)frame {
    if ((self=[super initWithFrame:frame])) {
        self.wantsLayer=YES;
        self.layer.backgroundColor=SFInk().CGColor;
        self.layer.cornerRadius=10;
        self.layer.masksToBounds=YES;
        _surface=[CALayer layer];
        _surface.contentsGravity=kCAGravityResizeAspect;
        [self.layer addSublayer:_surface];
        _marks=[[SFMarks alloc] initWithFrame:self.bounds];
        _marks.wantsLayer=YES;
        [self addSubview:_marks];
    }
    return self;
}
- (BOOL)acceptsFirstResponder { return YES; }
- (SFRect)desktop {
    SFRect b=SFBox(self.bounds);
    return SFFit(_logical, (SFRect){8,8,b.w-16,b.h-16});
}
- (void)updateMarks {
    _marks.hidden=(_picture==nil);
    if (!_picture || _logical.w<=0 || _logical.h<=0) return;
    SFRect box=SFOnDisplay(_logical,_selection.box,self.desktop);
    if (!SFSame(box,_marks.box) || _marks.whole!=_selection.whole) {
        _marks.box=box;
        _marks.whole=_selection.whole;
        _marks.needsDisplay=YES;
    }
}
- (void)layout {
    [super layout];
    _marks.frame=self.bounds;
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    _surface.frame=SFNative(self.desktop);
    [CATransaction commit];
    [self updateMarks];
}
- (void)setPicture:(id)picture {
    _picture=picture;
    [CATransaction begin];
    [CATransaction setDisableActions:YES];
    _surface.frame=SFNative(self.desktop);
    _surface.contents=picture;
    [CATransaction commit];
    [self updateMarks];
}
- (SFPoint)point:(NSEvent*)e {
    NSPoint p=[self convertPoint:e.locationInWindow fromView:nil];
    SFRect d=self.desktop;
    return (SFPoint){(p.x-d.x)*_logical.w/d.w, (d.y+d.h-p.y)*_logical.h/d.h};
}
- (void)mouseDown:(NSEvent*)e {
    if (!_picture) return;
    [self.window makeFirstResponder:self];
    SFPoint p=[self point:e];
    SFRect r=_selection.box;
    _initial=_selection;
    double tolerance=12*_logical.w/self.desktop.w;
    _sx = fabs(p.x-r.x)<tolerance ? -1 : (fabs(p.x-r.x-r.w)<tolerance ? 1:0);
    _sy = fabs(p.y-r.y)<tolerance ? -1 : (fabs(p.y-r.y-r.h)<tolerance ? 1:0);
    if (_selection.whole) { _sx=0; _sy=0; }
    _dragging=YES;
    if (_sx && _sy) {
        _anchor=(SFPoint){r.x+(_sx<0?r.w:0),r.y+(_sy<0?r.h:0)};
    } else {
        _sx=0; _sy=0;
        BOOL inside = !_selection.whole && p.x>=r.x && p.x<=r.x+r.w && p.y>=r.y && p.y<=r.y+r.h;
        _anchor=inside ? (SFPoint){p.x-r.x-r.w/2,p.y-r.y-r.h/2} : (SFPoint){0};
        if (!inside) [self move:e commit:NO];
    }
}
- (void)move:(NSEvent*)e commit:(BOOL)commit {
    if (!_dragging || !_picture) return;
    SFPoint p=[self point:e];
    double width=_initial.whole ? fmin(1280,_logical.w*.8) : _initial.box.w;
    SFSelection f = _sx ? SFResize(_logical,_anchor,p,_sx,_sy) :
        SFFrame(_logical,(SFPoint){p.x-_anchor.x,p.y-_anchor.y},width);
    if (commit) _dragging=NO;
    [_editor edit:f commit:commit];
}
- (void)mouseDragged:(NSEvent*)event { [self move:event commit:NO]; }
- (void)mouseUp:(NSEvent*)event { [self move:event commit:YES]; }
- (void)cancelDrag { _dragging=NO; }
- (void)keyDown:(NSEvent*)e {
    if (_dragging && e.keyCode==53) {
        _dragging=NO;
        [_editor edit:_initial commit:YES];
        return;
    }
    if (!_picture || _selection.whole || e.keyCode<123 || e.keyCode>126) {
        [super keyDown:e]; return;
    }
    SFPoint c=SFCenter(_selection.box);
    double amount=(e.modifierFlags & NSEventModifierFlagShift)?40:4;
    if (e.keyCode==123) c.x-=amount;
    if (e.keyCode==124) c.x+=amount;
    if (e.keyCode==125) c.y+=amount;
    if (e.keyCode==126) c.y-=amount;
    [_editor edit:SFFrame(_logical,c,_selection.box.w) commit:YES];
}
@end
