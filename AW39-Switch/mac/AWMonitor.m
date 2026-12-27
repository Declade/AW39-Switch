#import "AWMonitor.h"
#import "AWPointer.h"
#include <time.h>

static double nowSeconds(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC,&t);
    return (double)t.tv_sec+(double)t.tv_nsec/1000000000;
}
static bool mouseBusy(void) {
    return [NSEvent pressedMouseButtons]!=0 || ([NSEvent modifierFlags] &
        (NSEventModifierFlagControl|NSEventModifierFlagOption|NSEventModifierFlagCommand|NSEventModifierFlagShift))!=0;
}
static NSScreen *alienwareScreen(void) {
    NSScreen *found=nil;
    for (NSScreen *s in NSScreen.screens) {
        CGDirectDisplayID screen=[s.deviceDescription[@"NSScreenNumber"] unsignedIntValue];
        unsigned int model=CGDisplayModelNumber(screen);
        bool known=CGDisplayVendorNumber(screen)==0x10ac && (model==0xa2fb || model==0xa2f9);
        if (!known && ![s.localizedName containsString:@"AW3926QW"]) continue;
        if (found) return nil;
        found=s;
    }
    return found;
}
static AWPoint localPoint(NSRect bounds) {
    NSPoint pos=NSEvent.mouseLocation;
    return (AWPoint){pos.x-bounds.origin.x,bounds.origin.y+bounds.size.height-pos.y};
}
@interface AWMonitor ()
- (BOOL)crossingIsCurrent;
- (void)pointerTick:(NSUInteger)ticket;
- (void)beginUSB:(BOOL)automatic;
@end
static bool verifyCrossing(void *context) {
    AWMonitor *monitor=(__bridge AWMonitor*)context;
    __block BOOL current=NO;
    dispatch_sync(dispatch_get_main_queue(),^{current=[monitor crossingIsCurrent];});
    return current;
}

static NSString *portLabel(int p) {
    switch (p) {
        case AW_DP:return @"DisplayPort";
        case AW_USB:return @"USB-C";
        case AW_H1:return @"HDMI 1";
        case AW_H2:return @"HDMI 2";
        default:return @"Unknown";
    }
}
static NSString *deviceName(int p) {
    if (p==AW_DP) return @"Windows PC";
    if (p==AW_USB) return @"Work Mac";
    if (p==AW_H2) return @"Private Mac";
    return portLabel(p);
}
static NSString *layoutName(int m) {
    switch (m) {
        case AW_STACKR:return @"Stack right";
        case AW_STACKL:return @"Stack left";
        case AW_COLUMNS:return @"Three columns";
        case AW_EQUAL:return @"Equal halves";
        case AW_WIDEL:return @"Wide left";
        case AW_WIDER:return @"Wide right";
        case AW_INSET:return @"Small inset";
        case AW_LARGE:return @"Large inset";
        default:return @"Full screen";
    }
}
static BOOL inset(int m) {return m==AW_INSET || m==AW_LARGE;}
static NSString *usbPresence(int here) {return here<0 ? @"unknown" : here ? @"connected" : @"missing";}
static NSString *position(int mode,int i) {
    if (mode==AW_STACKR) return @[@"LEFT",@"TOP RIGHT",@"BOTTOM RIGHT"][i];
    if (mode==AW_STACKL) return @[@"RIGHT",@"BOTTOM LEFT",@"TOP LEFT"][i];
    if (mode==AW_COLUMNS) return @[@"LEFT",@"CENTER",@"RIGHT"][i];
    if (inset(mode)) return i ? @"INSET" : @"MAIN";
    return i ? @"RIGHT" : @"LEFT";
}
static NSString *setting(int slot) { return [NSString stringWithFormat:@"AW39.layout.%d",slot+1]; }
static NSMenuItem *entry(NSMenu *menu,NSString *name,id target,SEL action,NSInteger tag) {
    NSMenuItem *it=[[NSMenuItem alloc] initWithTitle:name action:action keyEquivalent:@""];
    it.tag=tag; it.target=target; it.enabled=YES; [menu addItem:it];
    return it;
}

@interface AWTile:NSView
@property(nonatomic,strong) NSButton *pick;
- (instancetype)initWithTarget:(id)target index:(int)i;
- (void)configure:(int)port place:(NSString*)place narrow:(BOOL)narrow;
@end
@implementation AWTile {
    NSTextField *_position, *_portLabel;
    NSColor *_fill;
}
- (instancetype)initWithTarget:(id)target index:(int)i {
    if ((self=[super initWithFrame:NSZeroRect])) {
        _position=SFText(self,@"",11,NSFontWeightSemibold);
        _position.textColor=[NSColor whiteColor];
        _portLabel=SFText(self,@"",12,NSFontWeightMedium);
        _portLabel.alignment=NSTextAlignmentCenter;
        _portLabel.textColor=[[NSColor whiteColor] colorWithAlphaComponent:.86];
        _pick=SFButton(self,@"",target,@selector(pickPort:)); _pick.tag=i;
        _pick.toolTip=@"Choose a port. Selecting an occupied port exchanges the two inputs.";
    }
    return self;
}
- (void)configure:(int)p place:(NSString*)place narrow:(BOOL)narrow {
    _position.stringValue=place;
    _pick.title=[deviceName(p) stringByAppendingString:@"  ▾"];
    _portLabel.stringValue=portLabel(p);
    _fill=p==AW_DP ? [NSColor colorWithSRGBRed:.075 green:.31 blue:.30 alpha:1] :
        p==AW_USB ? [NSColor colorWithSRGBRed:.26 green:.22 blue:.46 alpha:1] :
        p==AW_H2 ? [NSColor colorWithSRGBRed:.16 green:.28 blue:.45 alpha:1] :
        [NSColor colorWithSRGBRed:.40 green:.26 blue:.16 alpha:1];
    CGFloat w=self.bounds.size.width,h=self.bounds.size.height;
    CGFloat center=narrow?w*.31:w/2, button=fmin(163,w-18);
    _position.hidden=h<87; _portLabel.hidden=h<98 || [deviceName(p) isEqualToString:portLabel(p)];
    SFPlace(_position,14,10,w-28,16);
    SFPlace(_pick,center-button/2,h/2-19,button,38);
    SFPlace(_portLabel,center-button/2,h/2+21,button,18);
    self.needsDisplay=YES;
}
- (void)drawRect:(NSRect)dirty {
    [[NSColor controlBackgroundColor] setFill]; NSRectFill(self.bounds);
    [_fill setFill];
    [[NSBezierPath bezierPathWithRoundedRect:self.bounds xRadius:10 yRadius:10] fill];
}
@end

@interface AWNoticeView : NSView
@end
@implementation AWNoticeView
- (void)drawRect:(NSRect)dirty {
    [[NSColor colorWithSRGBRed:.082 green:.106 blue:.141 alpha:1] setFill];
    [[NSBezierPath bezierPathWithRoundedRect:self.bounds xRadius:20 yRadius:20] fill];
}
@end

@implementation AWMonitor {
    __weak id<AWHost> _host;
    NSView *_root,*_panel;
    NSImageView *_logo;
    NSTextField *_brand,*_link,*_slotLabel,*_hint,*_key,*_title,*_status,*_tip;
    NSSegmentedControl *_pages;
    SFCard *_sidebar,*_editor;
    NSButton *_slots[4], *_mode, *_save, *_apply, *_full, *_check, *_copy, *_stack, *_usb;
    NSMenuItem *_menu[7],*_followItem;
    NSButton *_follow;
    NSScreen *_awScreen;
    id _followActivity;
    NSWindow *_notice;
    NSTextField *_noticeLabel;
    NSUInteger _noticeTicket;
    BOOL _following,_suspended,_stopped,_automatic;
    int _owner,_reconnectReads;
    NSUInteger _followTicket,_screenRevision,_requestRevision;
    double _nextProbe,_refreshAfter,_requestedAt;
    AWCrossing _crossing;
    AWTile *_tiles[3];
    AWProfile _stored[4],_draft[4],_testProfile;
    BOOL _confirmed[5],_busy,_known,_testing,_quitting,_pendingFull,_switching,_usbBusy;
    int _current,_testSlot,_remaining;
    NSUInteger _trialID;
    AWState _last;
    AWChange _trial;
    EventHotKeyRef _hot[6];
}
- (instancetype)initWithRoot:(NSView*)root host:(id<AWHost>)host {
    if (!(self=[super init])) return nil;
    _root=root; _host=host;
    _logo=[NSImageView new]; _logo.image=NSApp.applicationIconImage; [root addSubview:_logo];
    _brand=SFText(root,@"AW39 Switch",20,NSFontWeightBold);
    _link=SFText(root,@"AW3926QW",12,NSFontWeightMedium);
    _link.textColor=[NSColor secondaryLabelColor]; _link.alignment=NSTextAlignmentRight;
    _pages=[NSSegmentedControl segmentedControlWithLabels:@[@"Monitor",@"Teams sharing"]
        trackingMode:NSSegmentSwitchTrackingSelectOne target:self action:@selector(page:)];
    _pages.controlSize=NSControlSizeLarge; _pages.selectedSegment=0;
    [root addSubview:_pages];
    _sharing=[[NSView alloc] initWithFrame:NSZeroRect];
    _panel=[[NSView alloc] initWithFrame:NSZeroRect];
    _sharing.hidden=YES;
    [root addSubview:_sharing]; [root addSubview:_panel];
    _sidebar=[SFCard new]; _editor=[SFCard new];
    [_panel addSubview:_sidebar]; [_panel addSubview:_editor];
    _slotLabel=SFText(_sidebar,@"Presets",16,NSFontWeightSemibold);
    for (int i=0;i<4;i++) {
        uint32_t data=(uint32_t)[NSUserDefaults.standardUserDefaults integerForKey:setting(i)];
        _stored[i]=_draft[i]=AWDecode(data,i);
        _confirmed[i]=(data&0xffffff)==AWEncode(_stored[i]) && (data&0x1000000)!=0;
        _slots[i]=SFButton(_sidebar,@"",self,@selector(selectSlot:)); _slots[i].tag=i;
    }
    _confirmed[4]=[NSUserDefaults.standardUserDefaults integerForKey:@"AW39.original"]==AWEncode(AWDefault(0));
    _stack=SFButton(_sidebar,@"Three sources",self,@selector(menuSwitch:));
    _stack.tag=5;
    _stack.toolTip=@"Windows on the left, USB-C above HDMI 2 on the right. This stays available when you edit presets.";
    _full=SFButton(_sidebar,@"Full screen on Mac",self,@selector(full:));
    _usb=SFButton(_sidebar,@"Switch USB",self,@selector(switchUSB:));
    _usb.toolTip=@"Move the entire hub between Windows and USB-C in the current split. Eject USB drives first.";
    _check=SFButton(_sidebar,@"Check display and USB",self,@selector(refreshConnection:));
    _check.toolTip=@"Read the AW39 connection and check the Logitech G915 and Razer Basilisk receivers on this Mac.";
    _follow=[NSButton checkboxWithTitle:@"Follow mouse" target:self action:@selector(toggleFollow:)];
    _follow.toolTip=@"Enable on both computers. Eject USB drives before moving the hub.";
    [_sidebar addSubview:_follow];
    _owner=-1;
    _key=[NSTextField wrappingLabelWithString:@""]; [_sidebar addSubview:_key];
    _key.textColor=[NSColor secondaryLabelColor]; _key.font=[NSFont systemFontOfSize:12 weight:NSFontWeightRegular];
    _title=SFText(_editor,@"",19,NSFontWeightBold);
    _mode=SFButton(_editor,@"",self,@selector(menuMode:));
    for (int i=0;i<3;i++) {
        _tiles[i]=[[AWTile alloc] initWithTarget:self index:i];
        [_editor addSubview:_tiles[i]];
    }
    _hint=SFText(_editor,@"Click a pane to choose a source. Selecting a port already in use swaps the two panes.",12,NSFontWeightRegular);
    _hint.textColor=[NSColor secondaryLabelColor];
    _status=[NSTextField wrappingLabelWithString:@"Check the connection to use monitor controls. Teams sharing works independently."];
    [_editor addSubview:_status];
    _status.font=[NSFont systemFontOfSize:13 weight:NSFontWeightRegular];
    _tip=SFText(_editor,@"",12,NSFontWeightMedium);
    _tip.textColor=[NSColor secondaryLabelColor];
    _save=SFButton(_editor,@"Save preset",self,@selector(save:));
    _apply=SFButton(_editor,@"Try layout",self,@selector(apply:));
    _apply.bezelColor=SFBlue();
    _copy=SFButton(_editor,@"Copy active split",self,@selector(copyActive:));
    [self layout];
    return self;
}

- (void)layout {
    CGFloat w=_root.bounds.size.width,h=_root.bounds.size.height;
    SFPlace(_logo,22,6,47,47); SFPlace(_brand,73,15,155,28);
    SFPlace(_pages,w/2-130,10,260,39);
    [_pages setWidth:108 forSegment:0]; [_pages setWidth:142 forSegment:1];
    SFPlace(_link,w-330,17,305,23);
    SFPlace(_sharing,0,60,w,h-60); SFPlace(_panel,0,60,w,h-60);
    CGFloat height=h-95, width=w-291;
    SFPlace(_sidebar,23,10,228,height);
    SFPlace(_editor,267,10,width,height);
    SFPlace(_slotLabel,20,19,180,25);
    for (int i=0;i<4;i++) SFPlace(_slots[i],14,55+i*48,200,40);
    SFPlace(_stack,14,249,200,40);
    SFPlace(_full,14,293,200,40);
    SFPlace(_usb,14,337,200,40);
    SFPlace(_check,14,381,200,40);
    SFPlace(_follow,20,424,188,26);
    SFPlace(_key,20,height-71,188,63);
    SFPlace(_title,21,17,width-236,32);
    SFPlace(_mode,width-209,12,192,42);
    CGFloat ch=fmin(height-230,(width-42)*27/64), cw=ch*64/27, x=(width-cw)/2, y=66;
    int m=_testing?_testProfile.mode:_draft[_current].mode;
    _tiles[2].hidden=AWCount(m)<3;
    if (m==AW_COLUMNS) {
        for(int i=0;i<3;i++) SFPlace(_tiles[i],x+i*(cw+5)/3,y,(cw-10)/3,ch);
    } else if (m==AW_STACKR || m==AW_STACKL) {
        BOOL right=m==AW_STACKR;
        CGFloat other=right?x+(cw+5)/2:x;
        SFPlace(_tiles[0],right?x:other+(cw+5)/2,y,(cw-5)/2,ch);
        SFPlace(_tiles[right?1:2],other,y,(cw-5)/2,(ch-5)/2);
        SFPlace(_tiles[right?2:1],other,y+(ch+5)/2,(cw-5)/2,(ch-5)/2);
    } else if (inset(m)) {
        CGFloat fraction=m==AW_LARGE?.42:.31;
        SFPlace(_tiles[0],x,y,cw,ch);
        SFPlace(_tiles[1],x+cw*(1-fraction)-12,y+12,cw*fraction,ch*fraction);
    } else {
        CGFloat ratio=m==AW_WIDER?.25:m==AW_WIDEL?.75:.5;
        SFPlace(_tiles[0],x,y,(cw-5)*ratio,ch);
        SFPlace(_tiles[1],x+(cw-5)*ratio+5,y,(cw-5)*(1-ratio),ch);
    }
    SFPlace(_hint,21,y+ch+10,width-42,20);
    SFPlace(_status,21,height-125,width-42,54);
    SFPlace(_copy,17,height-56,160,40);
    SFPlace(_tip,185,height-47,width-505,22);
    SFPlace(_save,width-307,height-56,133,40);
    SFPlace(_apply,width-169,height-56,151,40);
    [self update];
}
- (void)hideNotice {
    _noticeTicket++;
    [_notice orderOut:nil];
}
- (void)showNotice:(BOOL)local warning:(NSString*)warning {
    if (!_following || !_awScreen || _suspended || _quitting || _stopped || [_host presenting]) return;
    NSRect screen=_awScreen.frame;
    if (screen.size.width<220 || screen.size.height<160) return;
    NSRect box=NSMakeRect(screen.origin.x+round((screen.size.width-200)/2),
                          screen.origin.y+screen.size.height-80,200,40);
    if (!_notice) {
        _notice=[[NSWindow alloc] initWithContentRect:box styleMask:NSWindowStyleMaskBorderless
            backing:NSBackingStoreBuffered defer:NO];
        _notice.releasedWhenClosed=NO;_notice.opaque=NO;_notice.ignoresMouseEvents=YES;
        _notice.backgroundColor=[NSColor clearColor];_notice.hasShadow=NO;
        _notice.level=NSStatusWindowLevel;
        _notice.collectionBehavior=NSWindowCollectionBehaviorCanJoinAllSpaces |
            NSWindowCollectionBehaviorFullScreenAuxiliary | NSWindowCollectionBehaviorIgnoresCycle;
        _notice.contentView=[AWNoticeView new];
        _noticeLabel=SFText(_notice.contentView,@"",13,NSFontWeightSemibold);
        _noticeLabel.alignment=NSTextAlignmentCenter;
        SFPlace(_noticeLabel,5,11,190,20);
    }
    _noticeLabel.stringValue=warning?warning:(local?@"USB on Mac":@"Switching to Windows…");
    _noticeLabel.textColor=local?[NSColor colorWithSRGBRed:.46 green:.89 blue:.82 alpha:1]:[NSColor whiteColor];
    [_notice setFrame:box display:YES];
    [_notice orderFrontRegardless];
    NSUInteger ticket=++_noticeTicket;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,(int64_t)((local?.95:3.2)*NSEC_PER_SEC)),dispatch_get_main_queue(),^{
        if (ticket==self->_noticeTicket) [self hideNotice];
    });
}
- (void)updateFollowActivity {
    // Keep the edge sampler responsive when minimized, without preventing
    // display or computer sleep. Release the activity outside supported splits.
    BOOL tracking=_following && !_stopped && !_quitting && !_suspended &&
        _known && _awScreen && AWMacBorder(_last).side!=AW_EDGE_NONE;
    if (tracking && !_followActivity)
        _followActivity=[NSProcessInfo.processInfo beginActivityWithOptions:NSActivityUserInitiatedAllowingIdleSystemSleep
            reason:@"Follow the mouse across the AW39 divider"];
    else if (!tracking && _followActivity) {
        [NSProcessInfo.processInfo endActivity:_followActivity];
        _followActivity=nil;
    }
}
- (void)update {
    [self updateFollowActivity];
    AWProfile p=_testing?_testProfile:_draft[_current];
    BOOL unlocked=!_busy&&!_testing;
    for (int i=0;i<4;i++) {
        _slots[i].title=[NSString stringWithFormat:@"%d    %@",i+1,layoutName(_draft[i].mode)];
        _slots[i].bezelColor=_current==i&&(!_testing||_testSlot!=4)?SFBlue():nil;
        _slots[i].enabled=unlocked;
    }
    for (int i=1;i<5;i++) {
        _menu[i].enabled=unlocked;
        _menu[i].title=[NSString stringWithFormat:@"%d   %@%@",i,layoutName(_stored[i-1].mode),
            _hot[i]?[NSString stringWithFormat:@"     ⌃⌥⌘%d",i]:@""];
    }
    _stack.enabled=_menu[5].enabled=unlocked;
    _stack.bezelColor=_testing&&_testSlot==4?SFBlue():nil;
    _menu[5].title=_hot[5]?@"Three sources     ⌃⌥⌘9":@"Three sources";
    _usb.enabled=_menu[6].enabled=unlocked&&!_quitting;
    _menu[6].title=@"Switch USB";
    _follow.enabled=_followItem.enabled=unlocked&&!_quitting;
    _follow.state=_following?NSControlStateValueOn:NSControlStateValueOff;
    _followItem.title=_following?@"Stop following mouse":@"Follow mouse";
    _menu[0].enabled=!_quitting&&!_usbBusy;
    _menu[0].title=_hot[0]?@"Full screen on Mac     ⌃⌥⌘0":@"Full screen on Mac";
    for (int i=0;i<AWCount(p.mode);i++) {
        [_tiles[i] configure:p.input[i] place:position(p.mode,i) narrow:(i==0&&inset(p.mode))];
        _tiles[i].pick.enabled=unlocked;
    }
    BOOL edited=AWEncode(p)!=AWEncode(_stored[_current]);
    _title.stringValue=_testing&&_testSlot==4?@"Three sources   ·   Stack right":
        [NSString stringWithFormat:@"Preset %d   ·   %@%@",_current+1,layoutName(p.mode),edited?@"   •":@""];
    _mode.title=[layoutName(p.mode) stringByAppendingString:@"  ▾"];
    _mode.enabled=_check.enabled=unlocked;
    _full.enabled=!_busy;
    _apply.enabled=!_busy;
    _save.enabled=!_busy && (_testing || edited);
    _copy.enabled=unlocked && _known && _last.mode!=0;
    _link.stringValue=_busy?@"AW3926QW   ·   Connecting…":(_known ?
        [NSString stringWithFormat:@"AW3926QW   ·   %@   ·   %@",layoutName(_last.mode),portLabel(AWInput(_last,0))] :
        @"AW3926QW   ·   Not connected");
    BOOL active=_known&&_last.mode==p.mode;
    for (int i=0;i<AWCount(p.mode);i++) if (AWInput(_last,i)!=p.input[i]) active=NO;
    _apply.title=_testing?(_testSlot==4?@"Keep layout":@"Keep and save"):_busy?@"Working…":
        active?@"Full screen":(edited||!_confirmed[_current]?@"Try layout":@"Toggle layout");
    _save.title=_testing?[NSString stringWithFormat:@"Undo (%d)",_remaining]:@"Save preset";
    _tip.stringValue=_testing?@"":_hot[_current+1]?[NSString stringWithFormat:@"⌃⌥⌘%d   Toggle",_current+1]:@"Use menu bar";
    _key.stringValue=@"⌃⌥⌘ 1–4   Toggle preset\n⌃⌥⌘ 9      Three sources\n⌃⌥⌘ 0      Full screen";
    if (_following) {
        int side=_known?AWMacBorder(_last).side:AW_EDGE_NONE;
        _key.stringValue=!side || !_awScreen ? @"Waiting for a split with USB-C and DisplayPort." :
            _owner!=1 ? @"Waiting for the AW39 hub to reach this Mac." :
            side==AW_EDGE_INSET ? @"Move to the middle of an inset edge to return to Windows." :
            [NSString stringWithFormat:@"Cross the middle of the %@ edge to return to Windows.",
                @[@"",@"left",@"right",@"top",@"bottom"][side]];
    }
}
- (void)page:(id)sender {
    _panel.hidden=_pages.selectedSegment==1;
    _sharing.hidden=![_panel isHidden];
}
- (void)showSharing:(id)sender {
    _pages.selectedSegment=1; [self page:nil]; [_host bringControls:nil];
}
- (void)showMonitor:(id)sender {
    _pages.selectedSegment=0; [self page:nil]; [_host bringControls:nil];
}
- (void)selectSlot:(NSButton*)sender { _current=(int)sender.tag; [self layout]; }
- (void)pickPort:(NSButton*)sender {
    NSMenu *menu=[[NSMenu alloc] initWithTitle:@"Input"]; menu.autoenablesItems=NO;
    int inputs[]={AW_DP,AW_USB,AW_H1,AW_H2};
    for (int i=0;i<4;i++) {
        int p=inputs[i];
        NSString *label=p!=AW_H1?[NSString stringWithFormat:@"%@   ·   %@",deviceName(p),portLabel(p)]:portLabel(p);
        entry(menu,label,self,@selector(assign:),sender.tag*256+p);
    }
    [menu popUpMenuPositioningItem:nil atLocation:NSMakePoint(0,-4) inView:sender];
}
- (void)assign:(NSMenuItem*)sender {
    if (_busy||_testing) return;
    AWAssign(&_draft[_current],(int)sender.tag/256,sender.tag&255);
    [self update];
}
- (void)menuMode:(id)sender {
    NSMenu *menu=[[NSMenu alloc] initWithTitle:@"Layout"]; menu.autoenablesItems=NO;
    int modes[]={AW_STACKR,AW_COLUMNS,AW_STACKL,AW_EQUAL,AW_WIDEL,AW_WIDER,AW_INSET,AW_LARGE};
    for (int i=0;i<8;i++) {
        if (i==3||i==6) [menu addItem:NSMenuItem.separatorItem];
        entry(menu,layoutName(modes[i]),self,@selector(changeMode:),modes[i]);
    }
    [menu popUpMenuPositioningItem:nil atLocation:NSMakePoint(0,-4) inView:_mode];
}
- (void)changeMode:(NSMenuItem*)it {
    if (_busy||_testing) return;
    AWProfile *p=&_draft[_current];
    p->mode=(uint8_t)it.tag;
    int home=_known?AWHome(_last):AW_USB;
    if (AWCount(p->mode)==2 && p->input[2]==home) AWAssign(p,1,home);
    [self layout];
}
- (void)persist:(AWProfile)p slot:(int)i confirmed:(BOOL)accepted {
    _stored[i]=p; _confirmed[i]=accepted;
    [NSUserDefaults.standardUserDefaults setInteger:AWEncode(p)|(accepted?0x1000000:0) forKey:setting(i)];
    [self update];
}
- (void)save:(id)sender {
    if (_testing) { [self revert]; return; }
    if (_busy) return;
    [self persist:_draft[_current] slot:_current confirmed:NO];
    _status.stringValue=@"Saved on this Mac. The first switch will ask you to confirm the new layout.";
}
- (void)copyActive:(id)sender {
    if (!_known || !_last.mode || _busy||_testing) return;
    AWProfile p={_last.mode,{AWInput(_last,0),AWInput(_last,1),AWInput(_last,2)}};
    if (AWCount(p.mode)==2) {
        int ports[]={AW_DP,AW_USB,AW_H1,AW_H2};
        for (int i=0;i<4;i++) if (p.input[0]!=ports[i] && p.input[1]!=ports[i]) {p.input[2]=ports[i];break;}
    }
    if (!AWValid(p)) { _status.stringValue=@"The active input assignments are incomplete. Check the connection and try again.";return; }
    _draft[_current]=p; [self layout]; _status.stringValue=@"Copied the last detected split. Save to recall it later.";
}

- (void)attachMenu:(NSMenu *)menu {
    entry(menu,@"Monitor layouts",self,@selector(showMonitor:),0);
    for (int i=1;i<=4;i++) {
        NSString *title=[NSString stringWithFormat:@"Preset %d     ⌃⌥⌘%d",i,i];
        _menu[i]=entry(menu,title,self,@selector(menuSwitch:),i);
    }
    _menu[0]=entry(menu,@"Full screen on Mac     ⌃⌥⌘0",self,@selector(full:),0);
    _menu[5]=entry(menu,@"Three sources     ⌃⌥⌘9",self,@selector(menuSwitch:),5);
    _menu[6]=entry(menu,@"Switch USB",self,@selector(switchUSB:),6);
    _followItem=entry(menu,@"Follow mouse",self,@selector(toggleFollow:),0);
    [menu addItem:NSMenuItem.separatorItem];
    entry(menu,@"Teams sharing",self,@selector(showSharing:),0);
    [self update];
}
- (void)start {
    const UInt32 keys[]={29,18,19,20,21,25};
    for (UInt32 i=0;i<6;i++)
        RegisterEventHotKey(keys[i],controlKey|optionKey|cmdKey,(EventHotKeyID){'ShFr',10+i},
                            GetApplicationEventTarget(),0,&_hot[i]);
    _following=[NSUserDefaults.standardUserDefaults integerForKey:@"AW39.followMouse"]==1;
    if (_following) [self pointerTick:++_followTicket];
    [self refreshConnection:nil];
}
- (void)stop {
    _trialID++;
    _stopped=YES;_followTicket++;
    [self hideNotice];
    [self updateFollowActivity];
    for (int i=0;i<6;i++) {
        if (_hot[i]) UnregisterEventHotKey(_hot[i]);
        _hot[i]=NULL;
    }
}
- (BOOL)changing { return _switching || _testing || _quitting; }
- (void)finishOperation {
    _busy=NO; _switching=NO; _usbBusy=NO;
    _automatic=NO;
    _awScreen=_following?alienwareScreen():nil;
    AWResetCrossing(&_crossing,nowSeconds(),.32);
    if (_known) _reconnectReads=0;
    else if (_following && !_quitting && !_stopped && _reconnectReads<3)
        _refreshAfter=nowSeconds()+.8*(1<<_reconnectReads++);
    [self update];
    if (_quitting) {
        if (_testing) [self revert];
        else [NSApp replyToApplicationShouldTerminate:YES];
    } else if (_pendingFull) {
        _pendingFull=NO; [self full:nil];
    }
}
- (NSApplicationTerminateReply)prepareToQuit {
    if (!_busy && !_testing) return NSTerminateNow;
    _quitting=YES;
    if (!_busy) [self revert];
    return NSTerminateLater;
}
- (void)refreshConnection:(id)sender {
    if (_busy||_testing||_quitting) return;
    _busy=YES; [self update];
    _status.stringValue=@"Looking for an AW3926QW on this Mac…";
    dispatch_async(dispatch_get_global_queue(DISPATCH_QUEUE_PRIORITY_DEFAULT,0), ^{
        AWUSBDevices usb=AWMacDevices();
        int storage=usb.hub==1?AWMacStorage():0;
        AWState state={0};
        BOOL found=AWRead(AWMacTransport(),&state);
        const char *reason=AWConnectionHint();
        dispatch_async(dispatch_get_main_queue(), ^{
            self->_known=found;
            if (found) self->_last=state;
            NSString *detail=!found ? [NSString stringWithFormat:@"%s",reason] :
                AWHome(state)!=AW_USB ? @"Use the work Mac on USB-C to move the hub." :
                usb.hub<0 || storage<0 ? @"Could not check the monitor hub for storage. Check USB and try again." :
                storage>0 ? @"USB switch paused. Eject and disconnect storage from the monitor first." :
                !usb.hub ? @"If you expect USB here, unlock this Mac and approve the known accessories." :
                !AWUSBReady(state) ? @"USB Switch needs an active split with DisplayPort and USB-C." :
                @"Follow mouse moves the USB hub at the divider. Eject USB drives first.";
            self->_status.stringValue=[NSString stringWithFormat:@"On this Mac   ·   Hub %@   ·   G915 %@   ·   Basilisk %@\n%@",
                usbPresence(usb.hub),usbPresence(usb.keyboard),usbPresence(usb.mouse),detail];
            [self finishOperation];
        });
    });
}
- (void)screenChanged {
    _screenRevision++;
    [self hideNotice];
    _reconnectReads=0;
    _awScreen=nil;
    [self updateFollowActivity];
    if (_following) _refreshAfter=nowSeconds()+1.8;
    AWResetCrossing(&_crossing,nowSeconds(),1.5);
}
- (void)suspendPointer { _suspended=YES;[self screenChanged]; }
- (void)resumePointer { _suspended=NO;[self screenChanged]; }
- (void)toggleFollow:(id)sender {
    if (_busy || _testing || _quitting) return;
    _following=!_following;
    _owner=-1;_reconnectReads=0;_nextProbe=0;_refreshAfter=0;_followTicket++;
    [NSUserDefaults.standardUserDefaults setInteger:_following?1:0 forKey:@"AW39.followMouse"];
    _awScreen=_following?alienwareScreen():nil;
    AWResetCrossing(&_crossing,nowSeconds(),.32);
    [self update];
    if (_following) {
        _status.stringValue=@"Enable Follow mouse on Windows too. Cross the middle of the divider. Keep drives off the monitor hub.";
        [self pointerTick:_followTicket];
        if (!_known || !_awScreen || !AWMacBorder(_last).side) [self refreshConnection:nil];
    } else _status.stringValue=@"Follow mouse is off. The picture and USB connection have not changed.";
}
- (BOOL)crossingIsCurrent {
    if (!_following || !_known || !_awScreen || _screenRevision!=_requestRevision ||
        _owner!=1 || _suspended || _stopped || _quitting) return NO;
    NSRect frame=_awScreen.frame;
    return AWMaySend(AWMacBorder(_last),localPoint(frame),frame.size.width,frame.size.height,
                     nowSeconds()-_requestedAt,mouseBusy());
}
- (void)landPointer:(BOOL)parking {
    if (!_awScreen || _quitting || _suspended || mouseBusy() || !_known) return;
    AWBorder edge=AWMacBorder(_last);
    if (!edge.side) return;
    CGDirectDisplayID screen=[_awScreen.deviceDescription[@"NSScreenNumber"] unsignedIntValue];
    CGRect bounds=CGDisplayBounds(screen);
    if (bounds.size.width<160 || bounds.size.height<160) return;
    AWPoint here=AWLanding(edge,bounds.size.width,bounds.size.height);
    int moved=CGWarpMouseCursorPosition((CGPoint){bounds.origin.x+here.x,bounds.origin.y+here.y});
    if (parking) return;
    if (moved==0)
        _status.stringValue=@"The AW39 hub is on this Mac. Cross the divider to return to Windows.";
    else _status.stringValue=@"Hub received. Move the pointer onto the AW39 to use it.";
}
- (void)validateArrival {
    _busy=YES;
    AWState previous=_last;
    NSUInteger revision=_screenRevision;
    AWPoint start=localPoint(_awScreen.frame);
    dispatch_async(dispatch_get_global_queue(DISPATCH_QUEUE_PRIORITY_DEFAULT,0), ^{
        AWState observed={0};
        BOOL valid=AWRead(AWMacTransport(),&observed);
        int present=AWMacHub();
        dispatch_async(dispatch_get_main_queue(), ^{
            self->_known=valid;
            self->_owner=present;
            self->_nextProbe=0;
            if (valid) self->_last=observed;
            [self finishOperation];
            if (self->_following && self->_awScreen && revision==self->_screenRevision &&
                valid && present==1 && AWMatches(previous,observed)) {
                NSRect f=self->_awScreen.frame;
                AWPoint p=localPoint(f);
                BOOL moving=(fabs(p.x-start.x)>8 || fabs(p.y-start.y)>8) &&
                    p.x>=36 && p.x<f.size.width-36 && p.y>=36 && p.y<f.size.height-36;
                if (!moving) [self landPointer:NO];
                else self->_status.stringValue=@"The AW39 hub is on this Mac.";
                [self showNotice:YES warning:nil];
            }
            if (!valid) self->_status.stringValue=@"The Mac received USB but the display did not reply. Check display and USB.";
        });
    });
}
- (void)pointerTick:(NSUInteger)ticket {
    if (!_following || _stopped || ticket!=_followTicket || _quitting) return;
    double now=nowSeconds(),delay=.4;
    if (_suspended || _busy || _testing) {
        AWResetCrossing(&_crossing,now,.32);
        if (!_suspended) delay=.08;
    }
    else if (_refreshAfter>0) {
        if (now>=_refreshAfter) {_refreshAfter=0;[self refreshConnection:nil];}
    } else if (_known && _awScreen && AWMacBorder(_last).side) {
        delay=.08;
        if (now>=_nextProbe) {
            _nextProbe=now+(_owner==1?.35:.075);
            int present=AWMacHub();
            if (present<0) AWResetCrossing(&_crossing,now,.32);
            else if (present!=_owner) {
                AWResetCrossing(&_crossing,now,.32);
                if (_owner==0 && present==1) [self validateArrival];
                else {
                    _owner=present;
                    _nextProbe=now+.075;
                    [self update];
                }
            }
        }
        if (_owner==1 && !_busy) {
            delay=.015;
            NSRect frame=_awScreen.frame;
            if (AWCross(&_crossing,AWMacBorder(_last),localPoint(frame),frame.size.width,frame.size.height,now,mouseBusy()))
                [self beginUSB:YES];
        }
    }
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,(int64_t)(delay*NSEC_PER_SEC)),dispatch_get_main_queue(),^{
        [self pointerTick:ticket];
    });
}
- (void)waitForUSBKeys:(int)remaining {
    if (_quitting || remaining<=0) {
        _status.stringValue=@"USB stayed where it was. Release Control and Option before trying again.";
        [self finishOperation];
        return;
    }
    if (mouseBusy()) {
        if (_automatic) { [self finishOperation];return; }
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW,NSEC_PER_SEC/30),dispatch_get_main_queue(),^{
            [self waitForUSBKeys:remaining-1];
        });
        return;
    }
    AWState expected=_last;
    BOOL automatic=_automatic;
    dispatch_async(dispatch_get_global_queue(DISPATCH_QUEUE_PRIORITY_DEFAULT,0), ^{
        AWState state={0};
        AWUSBResult result=automatic ? AWUSBAtEdge(AWMacTransport(),AWMacHub,&state,&expected,verifyCrossing,(__bridge void*)self) :
            AWUSBHandoff(AWMacTransport(),AWMacHub,&state);
        dispatch_async(dispatch_get_main_queue(), ^{
            self->_known=result!=AW_USB_OFFLINE && result!=AW_USB_PICTURE_UNKNOWN;
            if (self->_known) self->_last=state;
            NSString *message;
            switch (result) {
                case AW_USB_STORAGE: message=@"USB switch paused. Eject and unplug storage from the AW39, then try again.";break;
                case AW_USB_UNCHECKED: message=@"USB switch paused. Could not check the hub for storage. Check USB and try again.";break;
                case AW_USB_CANCELLED: message=@"USB stayed put. Cross the divider again when ready.";break;
                case AW_USB_RECEIVED: message=@"This Mac received the AW39 hub. Picture unchanged."; break;
                case AW_USB_RELEASED: message=@"This Mac released the AW39 hub. Check the mouse on Windows. Picture unchanged."; break;
                case AW_USB_NEEDS_SPLIT: message=@"USB Switch needs an existing split with DisplayPort and USB-C. The layout was left alone."; break;
                case AW_USB_WRONG_HOST: message=@"Use USB Switch on the work Mac connected directly to the AW39 via USB-C."; break;
                case AW_USB_OFFLINE: message=@"Cannot read the AW39. Check the direct USB-C cable and DDC/CI. Use the monitor’s USB Switch if needed."; break;
                case AW_USB_PICTURE_UNKNOWN: message=@"Could not verify the picture after the USB request. No retry was sent."; break;
                case AW_USB_PICTURE_CHANGED: message=@"The AW39 reported a different picture after the USB request. No further commands were sent."; break;
                case AW_USB_REJECTED: message=@"USB Switch was not confirmed. No retry was sent. Check DDC/CI or use PIP/PBP → USB Switch."; break;
                case AW_USB_UNVERIFIED: message=@"Picture unchanged. USB movement could not be verified. Check the receivers or use PIP/PBP → USB Switch."; break;
            }
            BOOL blocked=result==AW_USB_STORAGE || result==AW_USB_UNCHECKED;
            if (automatic && !blocked && result!=AW_USB_RELEASED && result!=AW_USB_CANCELLED &&
                result!=AW_USB_OFFLINE && result!=AW_USB_NEEDS_SPLIT) {
                self->_following=NO;self->_followTicket++;
                [NSUserDefaults.standardUserDefaults setInteger:0 forKey:@"AW39.followMouse"];
            }
            if (automatic && result!=AW_USB_RELEASED) [self hideNotice];
            if (result==AW_USB_RELEASED) {
                self->_owner=0;self->_nextProbe=0;
                if (automatic && self->_awScreen && self->_screenRevision==self->_requestRevision) {
                    NSRect f=self->_awScreen.frame;
                    AWPoint p=localPoint(f);
                    if ((p.x<0 || p.y<0 || p.x>=f.size.width || p.y>=f.size.height) &&
                        AWAtBorder(AWMacBorder(state),p,f.size.width,f.size.height) && AWMacHub()==0)
                        [self landPointer:YES];
                }
            }
            self->_status.stringValue=message;
            [self finishOperation];
            if (automatic && blocked)
                [self showNotice:NO warning:result==AW_USB_STORAGE?@"Drive on AW39":@"Check USB"];
        });
    });
}
- (void)switchUSB:(id)sender { [self beginUSB:NO]; }
- (void)beginUSB:(BOOL)automatic {
    if (_busy || _testing || _quitting) return;
    _automatic=automatic;_requestRevision=_screenRevision;_requestedAt=nowSeconds();
    _busy=YES; _usbBusy=YES;
    _status.stringValue=automatic?@"Checking the divider and USB connection…":@"Release the keys. Switching only the AW39 USB hub. Leave USB drives disconnected.";
    if (automatic) {
        double started=_requestedAt;
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW,450*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
            if (self->_automatic && self->_usbBusy && started==self->_requestedAt) [self showNotice:NO warning:nil];
        });
    }
    [self update];
    [self waitForUSBKeys:90];
}
- (void)menuSwitch:(NSMenuItem*)it { [self shortcut:(int)it.tag]; }
- (void)shortcut:(int)slot {
    if (slot==0) { [self full:nil]; return; }
    if (slot<1||slot>5||_busy||_quitting) return;
    if (_testing) {
        if (slot-1==_testSlot) [self revert]; else [self showMonitor:nil];
        return;
    }
    int index=slot-1;
    AWProfile profile=index==4?AWDefault(0):_stored[index];
    [self request:profile slot:index full:NO confirm:!_confirmed[index]];
}
- (void)full:(id)sender {
    if (_quitting || _usbBusy) return;
    if (_busy) { _pendingFull=YES; return; }
    _testing=NO; _trialID++; [self layout];
    [self request:_stored[_current] slot:_current full:YES confirm:NO];
}
- (void)apply:(id)sender {
    if (_busy||_quitting) return;
    if (_testing) {
        _testing=NO; _trialID++;
        if (_testSlot==4) {
            _confirmed[4]=YES;
            [NSUserDefaults.standardUserDefaults setInteger:AWEncode(_testProfile) forKey:@"AW39.original"];
        } else {
            _draft[_testSlot]=_testProfile;
            [self persist:_testProfile slot:_testSlot confirmed:YES];
        }
        _status.stringValue=@"Layout confirmed and saved. Use the same preset again to return to full screen on the Mac.";
        [self layout];
        return;
    }
    BOOL trial=!_confirmed[_current] || AWEncode(_draft[_current])!=AWEncode(_stored[_current]);
    [self request:_draft[_current] slot:_current full:NO confirm:trial];
}
- (void)request:(AWProfile)p slot:(int)i full:(BOOL)full confirm:(BOOL)confirm {
    _busy=YES; _switching=YES;
    [_host pauseForMonitor];
    _status.stringValue=@"Checking the selected inputs and waiting for the AW39…";
    [self update];
    dispatch_async(dispatch_get_global_queue(DISPATCH_QUEUE_PRIORITY_DEFAULT,0), ^{
        AWChange change=AWApply(AWMacTransport(),p,full);
        dispatch_async(dispatch_get_main_queue(), ^{
            [self received:change profile:p slot:i confirm:confirm undo:NO];
        });
    });
}
- (void)received:(AWChange)change profile:(AWProfile)p slot:(int)i confirm:(BOOL)confirm undo:(BOOL)undo {
    _known=change.result!=AW_UNAVAILABLE && change.result!=AW_FAILED;
    if (_known) _last=(change.result==AW_NOHOST || change.result==AW_INVALID)?change.before:change.after;
    switch(change.result) {
        case AW_OK:
            if (undo) _status.stringValue=@"Previous monitor layout restored.";
            else if (!change.after.mode)
                _status.stringValue=[NSString stringWithFormat:@"Full screen on %@.",portLabel(AWInput(change.after,0))];
            else if (confirm && change.changed) {
                _testing=YES; _testSlot=i; _testProfile=p; _trial=change;
                if (i<4) _current=i;
                _remaining=20;
                _status.stringValue=@"Check the panes and confirm before the timer ends, or the app will try to restore the previous layout.";
                [self layout];
                if (!_quitting && !_pendingFull) {
                    [self showMonitor:nil];
                    [self tick:++_trialID];
                }
            } else _status.stringValue=i==4?@"Three sources is active. Toggle it again to return to full screen on this Mac.":
                [NSString stringWithFormat:@"Preset %d is active. Toggle it again to return to full screen on this Mac.",i+1];
            break;
        case AW_UNAVAILABLE:
            _status.stringValue=undo ?
                @"The AW39 did not respond to undo. Use the Windows full-screen shortcut or the monitor joystick to restore your view." :
                @"No AW39 response. Check the Mac video cable and DDC/CI, or switch from Windows. Teams sharing works independently.";
            break;
        case AW_INVALID: _status.stringValue=@"Choose a different physical port for each pane."; break;
        case AW_NOHOST:
            _status.stringValue=[NSString stringWithFormat:@"Include this Mac’s %@ connection in the split so you can still control it.",portLabel(AWHome(change.before))]; break;
        case AW_RECOVERED: _status.stringValue=@"The AW39 rejected the layout. The previous view is restored. Check the input cables and display modes."; break;
        case AW_CHANGED: _status.stringValue=@"Another controller changed the monitor. The newer layout was left in place."; break;
        case AW_FAILED: _status.stringValue=@"Could not verify the monitor layout. Check the screen. Use Full screen on Mac or select the input with the joystick."; break;
    }
    if (!_quitting && !_pendingFull && change.result!=AW_OK) [self showMonitor:nil];
    [self finishOperation];
}
- (void)tick:(NSUInteger)generation {
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,NSEC_PER_SEC),dispatch_get_main_queue(),^{
        if (!self->_testing || self->_trialID!=generation) return;
        if (--self->_remaining<=0) [self revert];
        else { [self update]; [self tick:generation]; }
    });
}
- (void)revert {
    if (!_testing||_busy) return;
    _testing=NO; _trialID++; _busy=YES; _switching=YES;
    [_host pauseForMonitor];
    _status.stringValue=@"Restoring the previous monitor layout…";
    [self layout];
    AWChange trial=_trial;
    dispatch_async(dispatch_get_global_queue(DISPATCH_QUEUE_PRIORITY_DEFAULT,0), ^{
        AWChange result=AWUndo(AWMacTransport(),trial);
        dispatch_async(dispatch_get_main_queue(), ^{
            [self received:result profile:self->_testProfile slot:self->_testSlot confirm:NO undo:YES];
        });
    });
}
@end
