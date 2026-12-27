#import "Capture.h"
#import "Views.h"
#import "AWMonitor.h"
#include <stdio.h>
#include <string.h>
#include <stdlib.h>

static NSString *const audienceName = @"ShareFrame Audience";
static const double widths[] = {1280,1600,1920};
static BOOL smokeTest;
static NSString *measure(SFSize size) {
    return [NSString stringWithFormat:@"%.0f × %.0f",size.w,size.h];
}
static NSScreen *screenFor(CGDirectDisplayID ident) {
    for (NSScreen *s in NSScreen.screens)
        if ([s.deviceDescription[@"NSScreenNumber"] unsignedIntValue]==ident) return s;
    return nil;
}
static NSString *windowTitle(SCWindow *w) {
    NSString *app=w.owningApplication.applicationName ?: @"Window";
    if (!w.title.length || [app isEqualToString:w.title]) return app;
    return [NSString stringWithFormat:@"%@   ·   %@",app,w.title];
}
static NSMenuItem *item(NSMenu *menu, NSString *name, id target, SEL action, NSString *key) {
    NSMenuItem *it = [[NSMenuItem alloc] initWithTitle:name action:action keyEquivalent:key];
    it.target = target;
    it.enabled = action!=NULL;
    [menu addItem:it];
    return it;
}
static void alert(NSString *title, NSString *body) {
    NSAlert *a = [NSAlert new];
    a.messageText=title; a.informativeText=body;
    [a addButtonWithTitle:@"OK"];
    [a runModal];
}

@interface SFController : NSObject<NSApplicationDelegate,NSWindowDelegate,SFEditor,SFReceiver,AWHost>
- (void)toggle:(id)sender;
- (void)pointer:(id)sender;
- (void)layoutShortcut:(int)slot;
@end

static const UInt32 hotSignature = 'ShFr';
static OSStatus hotPress(EventHandlerCallRef handler,EventRef e,void *context) {
    EventHotKeyID key={0};
    if (GetEventParameter(e,kEventParamDirectObject,typeEventHotKeyID,NULL,sizeof(key),NULL,&key) ||
        key.signature!=hotSignature) return eventNotHandledErr;
    SFController *app=(__bridge SFController*)context;
    if (key.id==1) [app toggle:nil];
    else if (key.id==2) [app pointer:nil];
    else if (key.id>=10 && key.id<16) [app layoutShortcut:(int)key.id-10];
    else return eventNotHandledErr;
    return noErr;
}

@implementation SFController {
    AWMonitor *_aw;
    NSView *_canvas;
    NSWindow *_controls, *_audience, *_guide;
    SFGuide *_outline;
    SFCard *_inputCard, *_outputCard;
    NSTextField *_brand, *_status, *_sourceName, *_dimensions, *_editHint, *_sizeLabel, *_sizeValue;
    NSTextField *_slotLabel, *_viewerTitle, *_gain, *_reference, *_how, *_shortcuts, *_live;
    NSButton *_choose, *_stop, *_guideButton, *_center, *_setup, *_action, *_front, *_end;
    NSButton *_slots[3];
    NSSegmentedControl *_presets;
    SFStage *_stage;
    SFMonitor *_preview, *_screen;
    NSStatusItem *_menuBar;
    NSMenuItem *_menuHide, *_menuViews[3], *_menuStop;
    EventHotKeyRef _hotBlank, _hotFocus;
    EventHandlerRef _handler;
    SFSession _s;
    SFSelection _saved[3];
    SFCapture *_capture;
    id _image;
    CGDirectDisplayID _displayID;
    BOOL _windowMode, _demo, _loading, _editing;
    NSUInteger _request;
}

- (void)applicationDidFinishLaunching:(NSNotification *)note {
    NSSize area=NSScreen.mainScreen.visibleFrame.size;
    _controls = [[NSWindow alloc] initWithContentRect:NSMakeRect(0,0,fmin(1080,area.width-22),fmin(680,area.height-45))
        styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable|NSWindowStyleMaskMiniaturizable|NSWindowStyleMaskResizable
        backing:NSBackingStoreBuffered defer:NO];
    _controls.releasedWhenClosed=NO;
    _controls.title=@"AW39 Switch";
    _controls.contentMinSize=NSMakeSize(640,384);
    _controls.titlebarAppearsTransparent=YES;
    _controls.titleVisibility=NSWindowTitleHidden;
    _controls.backgroundColor=[NSColor windowBackgroundColor];
    [_controls center];
    _canvas=[[NSView alloc] initWithFrame:_controls.contentView.bounds];
    [_controls.contentView addSubview:_canvas];
    _aw=[[AWMonitor alloc] initWithRoot:_canvas host:self];
    [self menus];
    [self buildControls];
    [self layoutControls];
    _controls.delegate=self;
    [self sample:nil];
    [self bringControls:nil];
    NSNotificationCenter *center=NSWorkspace.sharedWorkspace.notificationCenter;
    for (NSString *name in @[NSWorkspaceWillSleepNotification,NSWorkspaceSessionDidResignActiveNotification,
                             NSWorkspaceScreensDidSleepNotification])
        [center addObserver:self selector:@selector(sleeping:) name:name object:nil];
    for (NSString *name in @[NSWorkspaceDidWakeNotification,NSWorkspaceSessionDidBecomeActiveNotification,
                             NSWorkspaceScreensDidWakeNotification])
        [center addObserver:self selector:@selector(awakeAgain:) name:name object:nil];
    EventTypeSpec spec={kEventClassKeyboard,kEventHotKeyPressed};
    InstallEventHandler(GetApplicationEventTarget(),hotPress,1,&spec,(__bridge void*)self,&_handler);
    if (smokeTest) [self runSmokeTest];
    else [_aw start];
}

- (void)buildControls {
    NSView *r=_aw.sharing;
    _brand=SFText(r,@"ShareFrame",23,NSFontWeightBold);
    _status=SFText(r,@"",13,NSFontWeightMedium);
    _setup=SFButton(r,@"Teams setup",self,@selector(help:));
    SFSymbol(_setup,@"questionmark.circle");
    _stop=SFButton(r,@"Stop",self,@selector(stop:));
    SFSymbol(_stop,@"stop.fill");
    _choose=SFButton(r,@"Choose source…",self,@selector(choose:));
    SFSymbol(_choose,@"rectangle.on.rectangle");
    _choose.bezelColor=SFBlue();

    _inputCard=[SFCard new]; [r addSubview:_inputCard];
    _sourceName=SFText(_inputCard,@"",16,NSFontWeightSemibold);
    _dimensions=SFText(_inputCard,@"",12,NSFontWeightMedium);
    _dimensions.alignment=NSTextAlignmentRight;
    _dimensions.textColor=[NSColor secondaryLabelColor];
    _stage=[[SFStage alloc] initWithFrame:NSZeroRect]; _stage.editor=self;
    [_stage setAccessibilityLabel:@"Source preview. Drag the selection, resize a corner, or use arrow keys."];
    [_inputCard addSubview:_stage];
    _editHint=SFText(_inputCard,@"",12,NSFontWeightRegular);
    _editHint.textColor=[NSColor secondaryLabelColor];
    _guideButton=[NSButton checkboxWithTitle:@"Show border" target:self action:@selector(guideChanged:)];
    _guideButton.state=NSControlStateValueOn;
    _guideButton.toolTip=@"Show the frame on your display. ShareFrame excludes it from the capture.";
    [_inputCard addSubview:_guideButton];
    _sizeLabel=SFText(_inputCard,@"Frame size",13,NSFontWeightSemibold);
    _sizeValue=SFText(_inputCard,@"",12,NSFontWeightMedium);
    _sizeValue.textColor=[NSColor secondaryLabelColor];
    _sizeValue.alignment=NSTextAlignmentRight;
    _presets=[NSSegmentedControl segmentedControlWithLabels:@[@"1280 × 720",@"1600 × 900",@"1920 × 1080",@"Fit all"]
        trackingMode:NSSegmentSwitchTrackingSelectOne target:self action:@selector(preset:)];
    _presets.controlSize=NSControlSizeLarge;
    [_presets setToolTip:@"Focus on text and small details." forSegment:0];
    [_presets setToolTip:@"Give content more room in a presentation." forSegment:1];
    [_presets setToolTip:@"Show two apps side by side." forSegment:2];
    [_presets setToolTip:@"Include the whole source without stretching it." forSegment:3];
    [_inputCard addSubview:_presets];
    _slotLabel=SFText(_inputCard,@"Saved views",13,NSFontWeightSemibold);
    for (int i=0;i<3;i++) {
        _slots[i]=SFButton(_inputCard,@"",self,@selector(slot:));
        _slots[i].tag=i;
    }
    _center=SFButton(_inputCard,@"Center",self,@selector(center:)); SFSymbol(_center,@"scope");

    _outputCard=[SFCard new]; [r addSubview:_outputCard];
    _viewerTitle=SFText(_outputCard,@"Audience preview",16,NSFontWeightSemibold);
    _live=SFText(_outputCard,@"",12,NSFontWeightSemibold);
    _live.alignment=NSTextAlignmentRight;
    _preview=[[SFMonitor alloc] initWithFrame:NSZeroRect];
    _preview.layer.cornerRadius=9; _preview.layer.masksToBounds=YES;
    [_outputCard addSubview:_preview];
    _gain=SFText(_outputCard,@"",25,NSFontWeightBold);
    _reference=SFText(_outputCard,@"",13,NSFontWeightRegular);
    _reference.textColor=[NSColor secondaryLabelColor];
    _action=SFButton(_outputCard,@"",self,@selector(action:));
    _front=SFButton(_outputCard,@"Bring forward",self,@selector(front:));
    _end=SFButton(_outputCard,@"Close",self,@selector(end:));
    _how=[NSTextField wrappingLabelWithString:@"In Teams, choose Share → Window → ShareFrame Audience."];
    _how.font=[NSFont systemFontOfSize:13 weight:NSFontWeightRegular];
    _how.textColor=[NSColor secondaryLabelColor]; [_outputCard addSubview:_how];
    _shortcuts=SFText(r,@"",12,NSFontWeightMedium);
    _shortcuts.textColor=[NSColor secondaryLabelColor];
    _shortcuts.alignment=NSTextAlignmentCenter;
}

- (void)layoutControls {
    // At 2x scaling the stacked Mac input may be only 540 points tall.
    // Scale the editor only, leaving source, guide and output geometry untouched.
    _canvas.frame=_controls.contentView.bounds;
    NSSize available=_canvas.frame.size;
    double scale=fmin(1,fmin(available.width/940,available.height/622));
    if (scale<=0) return;
    [_canvas setBoundsSize:NSMakeSize(available.width/scale,available.height/scale)];
    [_aw layout];
    NSSize root=_aw.sharing.bounds.size;
    CGFloat w=root.width, h=root.height, panel=h-116;
    CGFloat right=fmin(434,fmin(w*.34, (panel-277)*16/9+40));
    CGFloat left=w-right-64, cw=left-40, rw=right-40;
    SFPlace(_brand,24,15,145,32);
    SFPlace(_status,178,21,w-634,22);
    SFPlace(_setup,w-441,11,138,39); SFPlace(_stop,w-292,11,88,39);
    SFPlace(_choose,w-194,11,172,39);
    SFPlace(_inputCard,24,69,left,panel); SFPlace(_outputCard,left+40,69,right,panel);
    SFPlace(_sourceName,20,16,cw-157,23); SFPlace(_dimensions,left-173,20,153,19);
    SFPlace(_stage,20,54,cw,panel-230);
    SFPlace(_editHint,20,panel-167,cw-125,20);
    SFPlace(_guideButton,left-129,panel-168,114,22);
    SFPlace(_sizeLabel,20,panel-130,120,21);
    SFPlace(_sizeValue,138,panel-129,cw-118,20);
    SFPlace(_presets,16,panel-106,cw+8,37);
    for (int i=0; i<4; i++) [_presets setWidth:floor((cw-10)/4) forSegment:i];
    SFPlace(_slotLabel,20,panel-48,103,23);
    CGFloat slotW=fmin(94,(cw-236)/3);
    for (int i=0; i<3; i++) SFPlace(_slots[i],126+i*(slotW+6),panel-56,slotW,37);
    SFPlace(_center,left-122,panel-56,106,37);
    SFPlace(_viewerTitle,20,16,rw-88,24);
    SFPlace(_live,right-106,20,86,19);
    CGFloat ph=round(rw*9/16);
    SFPlace(_preview,20,54,rw,ph);
    SFPlace(_gain,20,ph+69,rw,35); SFPlace(_reference,20,ph+107,rw,21);
    CGFloat pos=panel-147;
    SFPlace(_action,16,pos,rw+8,40);
    SFPlace(_front,16,pos+44,rw*.61,36);
    SFPlace(_end,22+rw*.61,pos+44,rw*.39,36);
    SFPlace(_how,20,panel-60,rw,52);
    SFPlace(_shortcuts,24,h-33,w-48,20);
}
- (void)windowDidResize:(NSNotification *)n {
    if (n.object==_controls) [self layoutControls];
}
// Only the audience window receives the cropped image. The full source,
// guides, and editable preview stay in the controls process.
- (void)render {
    _stage.logical=_s.size;
    _stage.selection=_s.draft;
    _stage.picture=_image;
    id preview=SFCrop(_image,_s.size,_s.draft.box);
    [_preview show:preview];
    if (_s.open) {
        id visible=nil;
        if (SFVisible(&_s)) visible=SFSame(_s.published.box,_s.draft.box) ?
            preview : SFCrop(_image,_s.size,_s.published.box);
        [_screen show:visible];
    }
}
- (void)refresh {
    BOOL active=_s.hasImage;
    BOOL open=_s.open;
    BOOL live=SFVisible(&_s);
    BOOL whole=_s.draft.whole;
    _choose.enabled=!_loading;
    _choose.title=_loading ? @"Looking…" : @"Choose source…";
    _stop.enabled=_capture!=nil || _loading || open;
    _stop.toolTip=@"Stop ShareFrame capture and close its audience window.";
    _status.stringValue=_loading ? @"Finding displays and windows…" :
        (_demo ? @"Demo  ·  No screen access" : (!active ? @"Waiting for a frame…" :
        (_windowMode ? @"Single window" : @"Display region")));
    _status.textColor=[NSColor secondaryLabelColor];
    _dimensions.stringValue=active ? [measure(_s.size) stringByAppendingString:@" pt"] : @"";
    _guideButton.hidden=!_displayID;
    _editHint.stringValue=!active ? @"Make sure the selected source is visible." :
        (whole ? @"Click to zoom into any part of the preview." :
        (_editing && live ? @"Release to switch the audience view." : @"Drag to move. Pull a corner to resize."));
    SFRect b=_s.draft.box;
    _sizeValue.stringValue=whole ? @"Entire source  ·  Fit to 16:9" :
        [measure((SFSize){b.w,b.h}) stringByAppendingString:@" pt   ·   16:9"];
    _presets.enabled=active;
    NSInteger selected=whole ? 3 : -1;
    for (int i=0;i<3;i++) {
        if (!whole && fabs(widths[i]-b.w)<.5) selected=i;
        [_presets setEnabled:(active && widths[i]<=_s.size.w && widths[i]*9/16<=_s.size.h) forSegment:i];
        BOOL saved=_saved[i].box.w>0;
        _menuViews[i].enabled=active && saved && !_loading && !_editing;
        _slots[i].enabled=active;
        _slots[i].title=[NSString stringWithFormat:saved ? @"View %d" : @"+  %d",i+1];
        _slots[i].toolTip=saved ? @"Click to recall. Option-click to replace with the current frame." :
                                   @"Save this frame until the source changes.";
        [_slots[i] setAccessibilityLabel:[NSString stringWithFormat:saved ? @"Recall view %d" : @"Save view %d",i+1]];
    }
    _presets.selectedSegment=selected;
    _center.enabled=active&&!whole;
    _live.stringValue=open ? (live ? (_editing ? @"Adjusting" : @"Visible") : @"Hidden") : @"Private";
    _live.textColor=open ? (live ? [NSColor systemGreenColor] : [NSColor systemOrangeColor]) :
        [NSColor secondaryLabelColor];
    _viewerTitle.stringValue=(open && !live) || _editing ? @"Next view" : @"Audience preview";
    double gain=SFGain(_s.size,_s.draft);
    _gain.stringValue=!active ? @"No signal" : (whole || gain<1.005 ?
        (whole ? @"Fit entire source" : @"1× scale") : [NSString stringWithFormat:@"%.2f× larger",gain]);
    _reference.stringValue=!active ? @"Audience output is unavailable." : (whole ? @"Original proportions preserved." :
        (_windowMode ? @"than fitting this window in 16:9" : @"than fitting this screen in 16:9"));
    _action.enabled=active || live;
    _action.title=open ? (live ? @"Hide audience view" : @"Show audience view") :
        (_demo ? @"Open demo window" : @"Open audience window");
    _action.bezelColor=live ? nil : SFBlue();
    SFSymbol(_action,open ? (live ? @"eye.slash.fill" : @"eye.fill") : @"arrow.up.forward.square");
    _front.hidden=_end.hidden=!open;
    _how.stringValue=_demo && !open ? @"Try the demo, or choose a source to present your own content." :
        @"In Teams, choose Share → Window → ShareFrame Audience.";
    _menuStop.enabled=_stop.enabled;
    _menuHide.enabled=open && active;
    _menuHide.title=live ? @"Hide audience view" : @"Show audience view";
    _menuBar.button.image=[NSImage imageWithSystemSymbolName:live ? @"rectangle.inset.filled" :
        (open ? @"eye.slash" : @"viewfinder") accessibilityDescription:@"AW39 Switch"];
    [self shortcuts];
    [self render];
    [self updateGuide];
}

- (void)edit:(SFSelection)selection commit:(BOOL)commit {
    if (!_s.hasImage) return;
    _editing=!commit;
    SFEdit(&_s,selection,commit);
    [self refresh];
}
- (void)preset:(NSSegmentedControl *)sender {
    NSInteger i=sender.selectedSegment;
    if (i<0 || i>3) return;
    [self edit:i==3 ? SFWhole(_s.size) : SFFrame(_s.size,SFCenter(_s.draft.box),widths[i]) commit:YES];
}
- (void)center:(id)sender {
    [self edit:SFFrame(_s.size,SFCenter(SFWhole(_s.size).box),_s.draft.box.w) commit:YES];
}
- (void)slot:(NSButton*)sender {
    NSInteger i=sender.tag;
    if (_saved[i].box.w<=0 || (NSApp.currentEvent.modifierFlags & NSEventModifierFlagOption)) {
        _saved[i]=_s.draft;
        [self refresh];
    } else [self edit:_saved[i] commit:YES];
}
- (void)recall:(NSMenuItem*)sender {
    NSInteger i=sender.tag;
    if (_saved[i].box.w>0 && !_loading && !_editing) [self edit:_saved[i] commit:YES];
}
- (void)guideChanged:(id)sender { [self updateGuide]; }
- (void)updateGuide {
    NSScreen *screen=screenFor(_displayID);
    if (!screen || !_displayID || _guideButton.state!=NSControlStateValueOn || !_s.hasImage) {
        [_guide orderOut:nil];
        return;
    }
    if (!_guide) {
        _guide=[[NSWindow alloc] initWithContentRect:NSMakeRect(0,0,320,180)
            styleMask:NSWindowStyleMaskBorderless backing:NSBackingStoreBuffered defer:NO];
        _guide.releasedWhenClosed=NO; _guide.opaque=NO;
        _guide.backgroundColor=[NSColor clearColor];
        _guide.ignoresMouseEvents=YES; _guide.hasShadow=NO;
        _guide.level=NSStatusWindowLevel;
        _guide.collectionBehavior=NSWindowCollectionBehaviorCanJoinAllSpaces |
           NSWindowCollectionBehaviorFullScreenAuxiliary | NSWindowCollectionBehaviorIgnoresCycle;
        _outline=[SFGuide new]; _guide.contentView=_outline;
    }
    _outline.paused=_s.open && !SFVisible(&_s);
    _outline.needsDisplay=YES;
    SFRect b=SFOnDisplay(_s.size,_s.draft.box,SFBox(screen.frame));
    [_guide setFrame:SFNative(b) display:YES];
    [_guide orderFrontRegardless];
}
- (void)pointer:(id)sender {
    NSScreen *screen=screenFor(_displayID);
    if (!screen || !_displayID || !_s.hasImage || _editing || _loading) return;
    SFRect d=SFBox(screen.frame);
    NSPoint p=NSEvent.mouseLocation;
    if (p.x<d.x || p.x>=d.x+d.w || p.y<d.y || p.y>=d.y+d.h) return;
    SFPoint c={(p.x-d.x)*_s.size.w/d.w, (d.y+d.h-p.y)*_s.size.h/d.h};
    [self edit:SFFrame(_s.size,c,_s.draft.whole?1280:_s.draft.box.w) commit:YES];
}
- (void)resetSource {
    _request++; _loading=NO;
    [_capture stop]; _capture=nil;
    [self clearSelection];
    _demo=NO; _displayID=0; _windowMode=NO;
    [_guide orderOut:nil];
}
- (void)clearSelection {
    _image=nil; _s.hasImage=false; _editing=NO;
    [_stage cancelDrag]; _stage.picture=nil; _stage.needsDisplay=YES;
    memset(_saved,0,sizeof(_saved));
    SFHide(&_s); [_screen show:nil]; [_preview show:nil];
}
- (void)sample:(id)sender {
    [self resetSource]; _demo=YES;
    _sourceName.stringValue=@"Sample ultrawide";
    SFReset(&_s,(SFSize){3440,1440},false,1600);
    NSString *path=[NSBundle.mainBundle pathForResource:@"Desktop" ofType:@"png"];
    NSImage *demo=[[NSImage alloc] initWithContentsOfFile:path];
    CGImageRef ref=[demo CGImageForProposedRect:NULL context:nil hints:nil];
    _image=(__bridge id)ref;
    _s.hasImage=(_image!=nil);
    [self refresh];
}

- (void)choose:(id)sender {
    if (_loading) return;
    if ([_aw changing]) { [_aw showMonitor:nil]; return; }
    [_aw showSharing:nil];
    if (_s.open) SFHide(&_s);
    _loading=YES;
    NSUInteger request=++_request;
    [self refresh];
    [SCShareableContent getShareableContentExcludingDesktopWindows:YES onScreenWindowsOnly:YES
        completionHandler:^(SCShareableContent *content, NSError *error) {
            dispatch_async(dispatch_get_main_queue(), ^{
                if (request!=self->_request) return;
                self->_loading=NO;
                [self refresh];
                if (error || !content) {
                    alert(@"Couldn’t list screens and windows",
                        [NSString stringWithFormat:
                         @"%@\n\nCheck System Settings → Privacy & Security → Screen & System Audio Recording (or Screen Recording). Allow AW39 Switch, then quit and reopen it.",
                         error.localizedDescription ?: @"No shareable content was returned."]);
                    return;
                }
                [self showSources:content];
            });
        }];
}
- (void)showSources:(SCShareableContent*)content {
    NSMenu *menu=[[NSMenu alloc] initWithTitle:@"Choose source"];
    menu.autoenablesItems=NO;
    SCRunningApplication *me=nil;
    for (SCRunningApplication *app in content.applications)
        if (app.processID==getpid()) { me=app; break; }
    item(menu,@"DISPLAYS   ·   Select a region",nil,NULL,@"");
    for (SCDisplay *d in content.displays) {
        NSScreen *screen=screenFor(d.displayID);
        if (!screen) continue;
        NSString *title=[NSString stringWithFormat:@"%@   ·   %.0f × %.0f pt",screen.localizedName,
                        screen.frame.size.width,screen.frame.size.height];
        NSMenuItem *it=item(menu,title,self,@selector(selectSource:),@"");
        it.image=[NSImage imageWithSystemSymbolName:@"display" accessibilityDescription:nil];
        it.representedObject=me ? @[d,me] : @[d];
    }
    [menu addItem:NSMenuItem.separatorItem];
    item(menu,@"WINDOWS   ·   Show one window",nil,NULL,@"");
    NSArray *sorted=[content.windows sortedArrayUsingComparator:^NSComparisonResult(SCWindow *a, SCWindow *b) {
        return [windowTitle(a) localizedCaseInsensitiveCompare:windowTitle(b)];
    }];
    for (SCWindow *w in sorted) {
        if (!w.owningApplication || w.owningApplication.processID==getpid() || w.windowLayer!=0 ||
            w.frame.size.width<100 || w.frame.size.height<60) continue;
        NSString *name=windowTitle(w);
        if (name.length>70) name=[[name substringToIndex:69] stringByAppendingString:@"…"];
        NSMenuItem *it=item(menu,name,self,@selector(selectSource:),@"");
        it.image=[NSImage imageWithSystemSymbolName:@"macwindow" accessibilityDescription:nil];
        it.representedObject=@[w];
    }
    [menu addItem:NSMenuItem.separatorItem];
    item(menu,@"Use sample ultrawide",self,@selector(sample:),@"");
    [menu popUpMenuPositioningItem:nil atLocation:NSMakePoint(0,-4) inView:_choose];
}
- (void)selectSource:(NSMenuItem*)it {
    if ([_aw changing]) return;
    NSArray *objects=it.representedObject;
    id first=objects.firstObject;
    BOOL single=[first isKindOfClass:[SCWindow class]];
    if (!single && objects.count<2) {
        alert(@"ShareFrame couldn’t exclude its own windows",
              @"Try Choose source again, or choose a single app window. No display capture was started.");
        return;
    }
    [self resetSource];
    _windowMode=single;
    SCContentFilter *filter;
    if (single) {
        SCWindow *w=first;
        _sourceName.stringValue=windowTitle(w);
        filter=[[SCContentFilter alloc] initWithDesktopIndependentWindow:w];
    } else {
        SCDisplay *d=first;
        _displayID=d.displayID;
        _sourceName.stringValue=screenFor(_displayID).localizedName ?: @"Display";
        filter=[[SCContentFilter alloc] initWithDisplay:d excludingApplications:@[objects[1]] exceptingWindows:[NSArray array]];
    }
    _capture=[SFCapture new]; _capture.receiver=self;
    [self refresh];
    [_capture start:filter window:single];
}
- (void)capture:(SFCapture *)capture image:(id)image size:(SFSize)size {
    if (capture!=_capture) return;
    if (!image) {
        if (!_s.hasImage) return;
        [self clearSelection];
        [self refresh];
        return;
    }
    BOOL initial=!_s.hasImage;
    BOOL resized=fabs(_s.size.w-size.w)>2 || fabs(_s.size.h-size.h)>2;
    if (initial || resized) {
        BOOL fit=initial ? _windowMode : _s.draft.whole;
        double width=initial ? (size.w>=2400 && size.h>=900 ? 1600 : 1280) : _s.draft.box.w;
        [self clearSelection];
        SFReset(&_s,size,fit,width);
    }
    _image=image;
    _s.hasImage=true;
    if (initial || resized) [self refresh]; else [self render];
}
- (void)capture:(SFCapture *)capture failed:(NSString*)message {
    if (capture!=_capture) return;
    [self sample:nil];
    [self bringControls:nil];
    alert(@"Screen capture ended", [message stringByAppendingString:
          @"\n\nChoose a source to try again. Check Screen Recording permission if capture can’t start."]);
}
- (void)layoutShortcut:(int)slot { [_aw shortcut:slot]; }
- (BOOL)presenting {return _s.open || _capture!=nil || _loading;}
- (void)pauseForMonitor {
    if (_capture || _loading) {
        [self resetSource];
        _sourceName.stringValue=@"Sharing paused";
        [self refresh];
        _status.stringValue=@"Display changed · Choose source again";
    } else if (_s.open) {
        SFHide(&_s); [self refresh];
    }
}
- (void)applicationDidChangeScreenParameters:(NSNotification *)n {
    if (!_controls) return;
    [_aw screenChanged];
    NSRect visible=(_controls.screen ?: NSScreen.mainScreen).visibleFrame;
    NSRect old=_controls.frame;
    if (old.size.height>visible.size.height || old.size.width>visible.size.width) {
        old.size.height=fmin(visible.size.height,old.size.height);
        old.size.width=fmin(visible.size.width,old.size.width);
        old.origin=visible.origin;
        [_controls setFrame:old display:YES];
    }
    if (_loading) { [self pauseForMonitor]; return; }
    if (_capture) { SFHide(&_s); [self refresh]; }
    if (_displayID) {
        NSScreen *display=screenFor(_displayID);
        if (!display || (_s.hasImage &&
            (fabs(display.frame.size.width-_s.size.w)>2 || fabs(display.frame.size.height-_s.size.h)>2))) {
            [self pauseForMonitor];
        } else [self updateGuide];
    }
}
- (void)sleeping:(id)sender {
    [_aw suspendPointer];
    SFHide(&_s);
    [self refresh];
}
- (void)awakeAgain:(id)sender { [_aw resumePointer]; }
- (void)stop:(id)sender {
    [self end:nil]; [self sample:nil];
}
- (void)action:(id)sender {
    if ([_aw changing]) { [_aw showMonitor:nil]; return; }
    if (_s.open) { [self toggle:sender]; return; }
    if (!_s.hasImage || _loading) return;
    NSScreen *outScreen=_controls.screen ?: NSScreen.mainScreen;
    for (NSScreen *s in NSScreen.screens) {
        if (_displayID && s!=screenFor(_displayID)) { outScreen=s; break; }
    }
    NSRect area=outScreen.visibleFrame;
    double target=outScreen.backingScaleFactor>1 ? 1280 : 1920;
    double unit=floor(fmin(target/16, fmin((area.size.width-40)/16,(area.size.height-72)/9)));
    NSRect box=NSMakeRect(0,0,16*unit,9*unit);
    _audience=[[NSWindow alloc] initWithContentRect:box styleMask:NSWindowStyleMaskTitled |
        NSWindowStyleMaskClosable | NSWindowStyleMaskResizable backing:NSBackingStoreBuffered defer:NO];
    _audience.releasedWhenClosed=NO;
    _audience.title=audienceName;
    _audience.backgroundColor=SFInk();
    _audience.contentAspectRatio=NSMakeSize(16,9);
    _audience.contentMinSize=NSMakeSize(480,270);
    _audience.collectionBehavior=NSWindowCollectionBehaviorFullScreenNone;
    _screen=[[SFMonitor alloc] initWithFrame:box];
    _audience.contentView=_screen;
    _audience.delegate=self;
    NSSize outer=_audience.frame.size;
    [_audience setFrameOrigin:NSMakePoint(area.origin.x+floor((area.size.width-outer.width)/2),
                                         area.origin.y+floor((area.size.height-outer.height)/2))];
    SFOpen(&_s);
    [self refresh];
    [_audience makeKeyAndOrderFront:nil];
}
- (void)front:(id)sender {
    [NSApp activate];
    [_audience makeKeyAndOrderFront:nil];
}
- (void)end:(id)sender { [_audience close]; }
- (void)toggle:(id)sender {
    if (!_s.open) return;
    if (SFVisible(&_s)) SFHide(&_s);
    else if (!_loading && !_editing && ![_aw changing]) SFShow(&_s);
    [self refresh];
}
- (void)windowWillClose:(NSNotification*)n {
    if (n.object==_audience) {
        _s.open=_s.hidden=false;
        _s.published=_s.draft;
        _screen=nil; _audience=nil;
        [self refresh];
    } else if (n.object==_controls) [NSApp terminate:nil];
}
- (void)bringControls:(id)sender {
    [NSApp activate];
    [_controls makeKeyAndOrderFront:nil];
}
- (BOOL)applicationShouldHandleReopen:(NSApplication*)app hasVisibleWindows:(BOOL)any {
    [self bringControls:nil]; return YES;
}
- (void)menus {
    NSMenu *bar=[NSMenu new];
    NSMenuItem *appMenu=item(bar,@"AW39 Switch",nil,NULL,@"");
    NSMenu *app=[[NSMenu alloc] initWithTitle:@"AW39 Switch"];
    appMenu.submenu=app;
    appMenu.enabled=YES;
    item(app,@"Teams setup…",self,@selector(help:),@"?");
    [app addItem:NSMenuItem.separatorItem];
    item(app,@"Quit AW39 Switch",NSApp,@selector(terminate:),@"q");
    NSMenuItem *views=item(bar,@"View",nil,NULL,@"");
    NSMenu *view=[[NSMenu alloc] initWithTitle:@"View"];
    views.submenu=view;
    views.enabled=YES;
    item(view,@"Monitor layouts",_aw,@selector(showMonitor:),@"1");
    item(view,@"Teams sharing",_aw,@selector(showSharing:),@"3");
    item(view,@"Choose source…",self,@selector(choose:),@"o");
    item(view,@"Open or show audience window",self,@selector(openOrShow:),@"2");
    item(view,@"Hide or show audience content",self,@selector(toggle:),@"b");
    item(view,@"Stop capture",self,@selector(stop:),@".");
    item(view,@"Close window",nil,@selector(performClose:),@"w").enabled=YES;
    NSApp.mainMenu=bar;
    _menuBar=[NSStatusBar.systemStatusBar statusItemWithLength:NSVariableStatusItemLength];
    NSMenu *menu=[[NSMenu alloc] initWithTitle:@"AW39 Switch"];
    menu.autoenablesItems=NO;
    [_aw attachMenu:menu];
    _menuHide=item(menu,@"Hide audience view",self,@selector(toggle:),@"");
    for (int i=0;i<3;i++) {
        _menuViews[i]=item(menu,[NSString stringWithFormat:@"Recall view %d",i+1],self,@selector(recall:),@"");
        _menuViews[i].tag=i;
    }
    _menuStop=item(menu,@"Stop capture",self,@selector(stop:),@"");
    [menu addItem:NSMenuItem.separatorItem];
    item(menu,@"Quit AW39 Switch",NSApp,@selector(terminate:),@"");
    _menuBar.menu=menu;
}
- (void)openOrShow:(id)sender {
    if (_s.open) [self front:nil]; else [self action:nil];
}
- (void)shortcuts {
    UInt32 modifiers=cmdKey|optionKey|controlKey;
    if (_handler && _s.open && !_hotBlank) {
        RegisterEventHotKey(kVK_ANSI_B,modifiers,(EventHotKeyID){hotSignature,1},
                            GetApplicationEventTarget(),0,&_hotBlank);
    } else if (!_s.open && _hotBlank) {
        UnregisterEventHotKey(_hotBlank); _hotBlank=NULL;
    }
    if (_handler && _displayID && !_hotFocus) {
        RegisterEventHotKey(kVK_ANSI_F,modifiers,(EventHotKeyID){hotSignature,2},
                            GetApplicationEventTarget(),0,&_hotFocus);
    } else if (!_displayID && _hotFocus) {
        UnregisterEventHotKey(_hotFocus); _hotFocus=NULL;
    }
    NSString *blank=_hotBlank ? @"⌃⌥⌘B   Hide or show" : (_s.open ? @"⌘B   Hide or show in app" : @"⌘2   Open audience window");
    NSString *focus=_hotFocus ? @"⌃⌥⌘F   Frame pointer" : @"⌘O   Choose source";
    _shortcuts.stringValue=[NSString stringWithFormat:@"⌘3   Teams sharing         ·         %@         ·         %@         ·         ⌥ Click   Replace saved view",blank,focus];
}
- (void)help:(id)sender {
    alert(@"Presenting in Microsoft Teams",
        @"1. Choose a display to frame an area across apps, or pick one window to isolate it. Allow Screen Recording for AW39 Switch if prompted.\n\n"
         "2. Drag the blue box over your work. Try 1280 × 720 for text or 1600 × 900 for more room. Click an empty slot to remember a view.\n\n"
         "3. Open the audience window. In Teams choose Share → Window → ShareFrame Audience. Keep the window open. Check the Teams preview.\n\n"
         "4. Use the menu bar icon to return to the controls. Control–Option–Command–B hides or reveals the output. With a display selected, Control–Option–Command–F moves the frame to the pointer.\n\n"
         "Anything inside a display frame can appear, including alerts. Turn on Focus or use one window for sensitive work. End sharing in Teams, then click Stop here.");
}
- (NSApplicationTerminateReply)applicationShouldTerminate:(NSApplication*)app {
    SFHide(&_s); [_screen show:nil];
    return [_aw prepareToQuit];
}
- (void)applicationWillTerminate:(NSNotification*)n {
    [_aw stop];
    [_capture stop];
    if (_hotBlank) UnregisterEventHotKey(_hotBlank);
    if (_hotFocus) UnregisterEventHotKey(_hotFocus);
}
- (void)runSmokeTest {
    if (![_aw.sharing isHidden]) exit(9);
    [_controls.contentView display];
    [_aw showSharing:nil];
    if ([_aw.sharing isHidden]) exit(10);
    if (!_image || CGImageGetWidth((__bridge CGImageRef)_image)!=3440) exit(11);
    [self action:nil];
    if (!_audience || !SFVisible(&_s)) exit(12);
    [self toggle:nil];
    if (SFVisible(&_s)) exit(13);
    _presets.selectedSegment=0; [self preset:_presets];
    [self toggle:nil];
    id crop=SFCrop(_image,_s.size,_s.published.box);
    if (!crop || CGImageGetWidth((__bridge CGImageRef)crop)!=1280 ||
        CGImageGetHeight((__bridge CGImageRef)crop)!=720) exit(14);
    [_controls.contentView display]; [_audience.contentView display];
    [self pauseForMonitor];
    if (SFVisible(&_s)) exit(16);
    [_aw showMonitor:nil];
    if (![_aw.sharing isHidden]) exit(17);
    [self stop:nil];
    if (_s.open || !_demo || _capture!=nil) exit(15);
    puts("PASS: monitor editor, tabs, sample, preview, output, privacy, 720p crop, switch pause, shutdown");
    [NSApp terminate:nil];
}
@end

static const char *usbLabel(int here) {return here<0 ? "unknown" : here ? "present" : "absent";}
int main(int argc, const char *argv[]) {
    @autoreleasepool {
        if (argc==2 && (!strcmp(argv[1],"--status") || !strcmp(argv[1],"--usb-status"))) {
            if (!strcmp(argv[1],"--usb-status")) {
                AWUSBDevices usb=AWMacDevices();
                printf("On Mac: AW39 USB %s, Logitech G915 %s, Razer Basilisk %s\n",
                    usbLabel(usb.hub),usbLabel(usb.keyboard),usbLabel(usb.mouse));
                if (usb.hub==1) printf("USB storage on the monitor: %s\n",usbLabel(AWMacStorage()));
            }
            AWState s={0};
            if (!AWRead(AWMacTransport(),&s)) { fprintf(stderr,"%s\n",AWConnectionHint()); return 1; }
            printf("AW3926QW  mode %02X  primary %04X  secondary %04X  Mac input %02X\n",
                   s.mode,s.primary,s.extra,AWHome(s));
            if (!strcmp(argv[1],"--usb-status")) {
                puts(!AWUSBReady(s) ? "USB Switch needs an active DisplayPort + USB-C split." :
                    AWHome(s)!=AW_USB ? "Connect the work Mac directly via USB-C." :
                    "Compatible split. Keep USB drives off the monitor before switching.");
            }
            return 0;
        }
        smokeTest=argc>1 && strcmp(argv[1],"--smoke-test")==0;
        NSApplication *app=[NSApplication sharedApplication];
        [app setActivationPolicy:NSApplicationActivationPolicyRegular];
        __attribute__((objc_precise_lifetime)) SFController *controller=[SFController new];
        app.delegate=controller;
        [app run];
    }
    return 0;
}
