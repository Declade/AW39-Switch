#include "AWPanel.h"
#include "AWPointer.h"
#ifdef NDEBUG
#undef NDEBUG
#endif
#include <assert.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    AWState current;
    int writes;
    int muted;
    int ignore;
    int refuse;
    bool breakReads;
    bool changeVideo,loseAfter;
} Fake;
static int hub;
static int probe(void) { return hub; }
static unsigned waited,lag;
static void advance(unsigned ms) { waited+=ms; }
static int delayed(void) { return waited<lag ? 1 : hub; }
static void waitNever(unsigned ms) { (void)ms; }
static bool readFake(void *ctx,AWState *out) {
    Fake *d=ctx;
    if (d->breakReads) return false;
    if (d->muted>0) { d->muted--; return false; }
    *out=d->current;
    return true;
}
static bool sendFake(void *ctx,uint8_t feature,uint16_t value) {
    Fake *d=ctx;
    d->writes++;
    if (d->refuse==feature) return false;
    if (d->ignore==feature) return true;
    if (feature==AW_USB_SWITCH) {
        assert(value==AW_USB_TOGGLE);
        hub=!hub;
        if (d->changeVideo) d->current.mode=AW_FULL;
        if (d->loseAfter) d->breakReads=true;
    }
    else if (feature==AW_VIDEO_SWAP) {
        assert(value==AW_SWAP_PAIR && (d->current.mode==AW_EQUAL || d->current.mode==AW_WIDER || d->current.mode==AW_WIDEL));
        uint16_t prev=AWInput(d->current,0);
        d->current.primary=(d->current.primary&0xff00)|AWInput(d->current,1);
        d->current.extra=(d->current.extra&~31)|prev;
    }
    else if (feature==AW_MODE) { d->current.mode=value; d->muted=7; }
    else if (feature==AW_PRIMARY) d->current.primary=(d->current.primary&0xff00)|value;
    else if (feature==AW_EXTRA) {
        assert((d->current.extra&0xfc00)==(value&0xfc00));
        assert(AWCount(d->current.mode)>1);
        d->current.extra=value;
    } else assert(0);
    return true;
}
static void packets(void) {
    uint8_t bytes[12]={0};
    assert(AWRequest(bytes,AW_MODE,false,0)==4);
    assert(!memcmp(bytes,(uint8_t[]){0x82,1,0xe9,0x55},4));
    assert(AWRequest(bytes,AW_EXTRA,true,0x6e5b)==6);
    assert(bytes[0]==0x84 && bytes[1]==3 && bytes[2]==0xe8 && bytes[3]==0x6e && bytes[4]==0x5b);
    assert(AWRequest(bytes,0xd6,true,4)==0);
    assert(AWRequest(bytes,0xe5,true,0xf010)==6);
    assert(AWRequest(bytes,0xe5,true,0xf001)==0);
    assert(AWRequest(bytes,0xe7,false,0)==4);
    assert(AWRequest(bytes,0xe7,true,0xff00)==6);
    assert(bytes[0]==0x84 && bytes[1]==3 && bytes[2]==0xe7 && bytes[3]==0xff && bytes[4]==0);
    for (int v=0;v<=65535;v++) assert(AWRequest(bytes,0xe7,true,v)==(v==0xff00 ? 6u : 0u));
    uint8_t reply[12]={0x6e,0x88,2,0,0x60,1,0,14,0x12,0x0f,0,0};
    reply[10]=0x50;
    for (int i=0;i<10;i++) reply[10]^=reply[i];
    uint16_t value=0;
    assert(AWReply(reply,sizeof(reply),AW_PRIMARY,&value) && value==0x120f);
    assert(!AWReply(reply,sizeof(reply),AW_MODE,&value));
    assert(!AWReply(reply,10,AW_PRIMARY,&value));
    for (int n=0;n<11;n++) {
        reply[n]^=1; assert(!AWReply(reply,sizeof(reply),AW_PRIMARY,&value)); reply[n]^=1;
    }
    uint8_t edid[128]={0,255,255,255,255,255,255,0,0x10,0xAC};
    edid[93]=252; memcpy(edid+95,"AW3926QW\n    ",13);
    for (int i=0;i<127;i++) edid[127]-=edid[i];
    assert(AWPlausibleEDID(edid,128));
    edid[99]++; edid[127]--;
    assert(!AWPlausibleEDID(edid,sizeof(edid)));
    assert(!AWPlausibleEDID(NULL,0));
}
static void usbSwitch(void) {
    AWState out;
    Fake device={.current={0,0x1b0f,0x6e5b}};
    AWTransport io={&device,readFake,sendFake,waitNever,NULL};
    assert(AWUSBHandoff(io,probe,&out)==AW_USB_NEEDS_SPLIT && !device.writes);
    device.current=(AWState){AW_EQUAL,0x1b0f,0x12};
    assert(AWUSBHandoff(io,probe,&out)==AW_USB_NEEDS_SPLIT && !device.writes);
    device.current=(AWState){AW_STACKR,0x1b0f,0x1b};
    assert(AWUSBHandoff(io,probe,&out)==AW_USB_NEEDS_SPLIT && !device.writes);
    device.current=(AWState){AW_STACKR,0x120f,0x6e5b};
    assert(AWUSBHandoff(io,probe,&out)==AW_USB_WRONG_HOST && !device.writes);
    const unsigned delays[]={0,2750,5740,8500,9875,10250};
    io.wait=advance;
    for (unsigned i=0;i<sizeof delays/sizeof *delays;i++) {
        device=(Fake){.current={AW_EQUAL,0x1b1b,0x6e4f}};
        hub=1;lag=delays[i];waited=0;
        AWUSBResult result=AWUSBHandoff(io,delayed,&out);
        assert(result==(lag<=9875?AW_USB_RELEASED:AW_USB_UNVERIFIED));
        assert(device.writes==1 && waited<=10000 && (lag>0 || waited==250));
        assert(AWMatches(out,device.current));
    }
    io.wait=waitNever;
    for (int mode=1;mode<=255;mode++) if (AWCount(mode)>1) {
        AWState s={(uint16_t)mode,0x1b0f,0x6e5b};
        device=(Fake){.current=s};
        hub=0;
        assert(AWUSBHandoff(io,probe,&out)==AW_USB_RECEIVED && AWMatches(out,s) && device.writes==1);
        assert(AWUSBHandoff(io,probe,&out)==AW_USB_RELEASED && AWMatches(out,s) && device.writes==2);
        device.ignore=AW_USB_SWITCH;
        assert(AWUSBHandoff(io,probe,&out)==AW_USB_UNVERIFIED && device.writes==3);
        device.ignore=0;
        assert(AWUSBHandoff(io,NULL,&out)==AW_USB_UNVERIFIED && device.writes==4);
        device.changeVideo=true;
        assert(AWUSBHandoff(io,probe,&out)==AW_USB_PICTURE_CHANGED && device.writes==5);
        device=(Fake){.current=s,.loseAfter=true};
        assert(AWUSBHandoff(io,probe,&out)==AW_USB_PICTURE_UNKNOWN && device.writes==1);
    }
}
static bool nearEdge(void *c) {return *(bool *)c;}
static void pointerTests(void) {
    AWState split={AW_EQUAL,0x1b1b,0x6e4f};
    AWBorder right=AWMacBorder(split);
    assert(right.side==AW_EDGE_RIGHT);
    assert(AWMacBorder((AWState){AW_EQUAL,0x1b0f,0x6e5b}).side==AW_EDGE_LEFT);
    assert(!AWMacBorder((AWState){AW_EQUAL,0x120f,0x6e5b}).side);
    assert(!AWMacBorder((AWState){AW_FULL,0x1b1b,0x6e4f}).side);
    assert(!AWMacBorder((AWState){AW_COLUMNS,0x1b1b,AW_H2|(AW_DP<<5)}).side);
    AWBorder inset=AWMacBorder((AWState){AW_INSET,0x1b0f,0x6e5b});
    assert(inset.side==AW_EDGE_INSET);
    assert(AWAtBorder(inset,(AWPoint){0,400},1200,900) && AWAtBorder(inset,(AWPoint){600,899},1200,900));
    AWPoint center={560,400},at={1199,450},external={1240,450};
    AWCrossing watch={0};
    assert(!AWCross(&watch,right,at,1200,900,0,false));
    assert(!AWCross(&watch,right,at,1200,900,.20,false));
    assert(!AWCross(&watch,right,center,1200,900,.26,false));
    assert(AWCross(&watch,right,at,1200,900,.27,false));
    assert(!AWCross(&watch,right,at,1200,900,.40,false));
    assert(!AWCross(&watch,right,external,1200,900,.45,false));
    assert(AWMaySend(right,(AWPoint){2500,450},1200,900,.42,false));
    assert(!AWMaySend(right,center,1200,900,.42,false));
    assert(!AWMaySend(right,at,1200,900,.42,true));
    assert(!AWMaySend(right,at,1200,900,1.3,false));
    assert(!AWCrossedFrom(right,(AWPoint){1195,25},(AWPoint){2100,450},1200,900));
    for (int direction=AW_EDGE_LEFT;direction<=AW_EDGE_BOTTOM;direction++) {
        AWBorder border={direction,0,1};
        for (int jump=0;jump<2000;jump+=29) {
            AWCrossing sample={0};
            AWPoint end={direction==AW_EDGE_LEFT?-jump:direction==AW_EDGE_RIGHT?1199+jump:600,
                         direction==AW_EDGE_TOP?-jump:direction==AW_EDGE_BOTTOM?899+jump:450};
            assert(!AWCross(&sample,border,center,1200,900,0,false));
            assert(AWCross(&sample,border,end,1200,900,.016,false));
            assert(AWMaySend(border,end,1200,900,.4,false));
            assert(!AWCross(&sample,border,end,1200,900,.42,false));
            assert(!AWCross(&sample,inset,center,1200,900,.54,false));
            assert(AWCross(&sample,inset,end,1200,900,.56,false));
        }
    }
    for (int i=0;i<100;i++) assert(!AWCross(&watch,right,at,1200,900,.46+i*.025,false));
    assert(!AWCross(&watch,right,center,1200,900,3.0,false));
    assert(!AWCross(&watch,right,at,1200,900,3.1,true));
    assert(!AWCross(&watch,right,at,1200,900,3.3,false));
    assert(!AWAtBorder(right,(AWPoint){1199,12},1200,900));
    assert(!AWAtBorder(right,(AWPoint){1199,880},1200,900));
    assert(!AWAtBorder(right,AWLanding(right,1200,900),1200,900));
    assert(AWMacBorder((AWState){AW_STACKR,0x1b0f,0x6e5b}).side==AW_EDGE_LEFT);
    assert(AWMacBorder((AWState){AW_STACKR,0x1b12,AW_USB|(AW_DP<<5)}).side==AW_EDGE_BOTTOM);
    AWState out;
    Fake device={.current=split};
    AWTransport io={&device,readFake,sendFake,waitNever,NULL};
    bool there=true;
    hub=0;
    assert(AWUSBAtEdge(io,probe,&out,&split,nearEdge,&there)==AW_USB_CANCELLED && !device.writes);
    hub=1;there=false;
    assert(AWUSBAtEdge(io,probe,&out,&split,nearEdge,&there)==AW_USB_CANCELLED && !device.writes);
    there=true;
    device.current.mode=AW_WIDEL;
    assert(AWUSBAtEdge(io,probe,&out,&split,nearEdge,&there)==AW_USB_CANCELLED && !device.writes);
    device.current=split;
    assert(AWUSBAtEdge(io,probe,&out,&split,nearEdge,&there)==AW_USB_RELEASED && device.writes==1 && AWMatches(out,split));
    assert(AWUSBAtEdge(io,probe,&out,&split,nearEdge,&there)==AW_USB_CANCELLED && device.writes==1);
    AWProfile preferred=AWDecode(0,0);
    assert(preferred.mode==AW_EQUAL && preferred.input[0]==AW_USB && preferred.input[1]==AW_DP);
    device=(Fake){.current={0,0x1b0f,0x6e52}};
    AWChange applied=AWApply(io,preferred,false);
    assert(applied.result==AW_OK && AWMatches(applied.after,split) && device.writes==3);
    printf("PASS: fast pointer crossing, corner bypass, cancellation, cooldown, ownership, drags and Mac-left preset\n");
}
int main(void) {
    Fake device={.current={0,0x120f,0x6f7b}};
    AWTransport io={&device,readFake,sendFake,waitNever,NULL};
    packets();
    usbSwitch();
    pointerTests();
    AWProfile p=AWDefault(0);
    AWChange trial=AWApply(io,p,false);
    assert(trial.result==AW_OK && trial.changed && device.writes==2);
    assert(trial.after.mode==0x31 && trial.after.primary==0x120f && trial.after.extra==0x6e5b);
    assert(AWInput(trial.after,1)==AW_USB && AWInput(trial.after,2)==AW_H2);
    AWChange undo=AWUndo(io,trial);
    assert(undo.result==AW_OK && AWMatches(undo.after,trial.before));
    assert(AWUndo(io,trial).result==AW_OK);
    trial=AWApply(io,p,false);
    assert(trial.result==AW_OK);
    AWChange home=AWApply(io,p,false);
    assert(home.result==AW_OK && home.after.mode==0 && home.after.primary==0x1212);
    assert(AWUndo(io,trial).result==AW_CHANGED);
    device=(Fake){.current={0,0x120f,0x6f7b},.ignore=AW_EXTRA};
    assert(AWApply(io,p,false).result==AW_RECOVERED && device.current.mode==AW_FULL);
    device.refuse=AW_MODE;
    assert(AWApply(io,p,false).result==AW_RECOVERED);
    device=(Fake){.current={0,0x120f,0x6f7b},.breakReads=true};
    assert(AWApply(io,p,false).result==AW_UNAVAILABLE && !device.writes);
    device.breakReads=false;
    AWProfile invalid=p;
    invalid.input[2]=AW_DP;
    assert(!AWValid(invalid) && AWApply(io,invalid,false).result==AW_INVALID);
    assert(!device.writes);
    AWAssign(&p,1,AW_H2);
    assert(p.input[2]==AW_USB && p.input[1]==AW_H2);
    AWAssign(&p,1,AW_H1);
    assert(AWApply(io,p,false).result==AW_NOHOST && !device.writes);
    uint8_t ports[]={AW_DP,AW_USB,AW_H1,AW_H2};
    int tested=0;
    for (int mode=1;mode<=255;mode++) if (AWCount(mode)>1) {
        for (int i=0;i<4;i++) for (int j=0;j<4;j++) for (int k=0;k<4;k++) {
            AWProfile candidate={(uint8_t)mode,{ports[i],ports[j],ports[k]}};
            if (!AWValid(candidate)) continue;
            assert(AWEncode(AWDecode(AWEncode(candidate),0))==AWEncode(candidate));
            for (int host=0;host<4;host++) {
                device=(Fake){.current={0,(uint16_t)(ports[host]*257),0x6f7b}};
                AWChange result=AWApply(io,candidate,false);
                bool present=i==host || j==host || (AWCount(mode)==3 && k==host);
                if (present) {
                    if (ports[host]==AW_USB) {
                        AWBorder edge=AWMacBorder(result.after);
                        if (edge.side) assert(!AWAtBorder(edge,AWLanding(edge,1200,900),1200,900));
                    }
                    assert(result.result==AW_OK && result.after.mode==mode);
                    for(int t=0;t<AWCount(mode);t++) assert(AWInput(result.after,t)==candidate.input[t]);
                    assert(AWUndo(io,result).result==AW_OK && AWMatches(device.current,result.before));
                } else assert(result.result==AW_NOHOST && device.writes==0);
                tested++;
            }
        }
    }
    printf("PASS: %d layout and host cases, USB-only handoffs in all splits, 65536 E7 values, AW39 EDID, replies and recovery\n",tested);
    return 0;
}
