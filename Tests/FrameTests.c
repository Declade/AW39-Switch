#undef NDEBUG
#include <assert.h>
#include <stdio.h>
#include <math.h>
#include <stdint.h>
#include "../src/Frame.h"

static uint32_t seed = 0x3900;
static double randomUnit(void) {
    seed = seed * 1664525u + 1013904223u;
    return seed / 4294967296.0;
}
static void nearValue(double a, double b) { assert(fabs(a-b) < 0.00001); }
static void check(SFSize s, SFRect f) {
    assert(f.w>0 && f.h>0 && f.x>=-1e-6 && f.y>=-1e-6);
    assert(f.x+f.w<=s.w+1e-6 && f.y+f.h<=s.h+1e-6);
    nearValue(f.w/f.h,16.0/9.0);
}
int main(void) {
    SFSize uw = {3440,1440};
    SFSelection a = SFFrame(uw,(SFPoint){1720,720},1600);
    nearValue(a.box.x,920); nearValue(a.box.y,270); nearValue(SFGain(uw,a),2.15);
    SFSelection b = SFFrame(uw,(SFPoint){5,1440},1280);
    nearValue(b.box.y,720); nearValue(SFGain(uw,b),2.6875);
    SFRect d = SFOnDisplay(uw,b.box,(SFRect){-3440,260,3440,1440});
    nearValue(d.x,-3440); nearValue(d.y,260);
    SFRect p = SFPixels(uw,b.box,(SFSize){6880,2880});
    nearValue(p.y,1440); nearValue(p.w,2560);
    SFRect fit = SFFit((SFSize){1600,1200},(SFRect){0,0,1920,1080});
    nearValue(fit.x,240); nearValue(fit.w,1440);
    SFSize logical={960,540}, backingHD={1920,1080};
    SFRect active=SFWindowArea((SFRect){120,0,720,540},2,.75,backingHD,&logical);
    nearValue(active.x,240); nearValue(active.w,1440); nearValue(active.h,1080);
    nearValue(logical.w,960); nearValue(logical.h,720);
    active=SFWindowArea((SFRect){240,0,1440,1080},2,1,backingHD,&logical);
    nearValue(active.x,240); nearValue(logical.w,720); nearValue(logical.h,540);
    active=SFWindowArea((SFRect){0},0,0,backingHD,&logical);
    nearValue(active.w,1920); nearValue(logical.w,720);
    active=SFWindowArea((SFRect){-1,410,1920,900},1,1,backingHD,&logical);
    nearValue(active.x,0); nearValue(active.y,180); nearValue(logical.w,1920);
    for (int i=0; i<100000; ++i) {
        SFSize s = {80+floor(randomUnit()*9000),80+floor(randomUnit()*6000)};
        SFPoint pt = {(randomUnit()*2-.5)*s.w, (randomUnit()*2-.5)*s.h};
        SFSelection f = SFFrame(s,pt,randomUnit()*7500);
        check(s,f.box); assert(SFGain(s,f)>=.99999);
        int sx = (i&1)?1:-1, sy = (i&2)?1:-1;
        SFPoint pin = {f.box.x+(sx<0?f.box.w:0),f.box.y+(sy<0?f.box.h:0)};
        SFPoint target = {s.w*(randomUnit()*2-.5),s.h*(randomUnit()*2-.5)};
        SFRect r = SFResize(s,pin,target,sx,sy).box;
        check(s,r);
        nearValue(r.x+(sx<0?r.w:0),pin.x);
        nearValue(r.y+(sy<0?r.h:0),pin.y);
        SFSize backing = {ceil(s.w*1.5),ceil(s.h*1.5)};
        SFRect crop = SFPixels(s,r,backing);
        assert(crop.w>0 && crop.h>0 && crop.x+crop.w<=backing.w && crop.y+crop.h<=backing.h);
        assert(crop.x>=r.x*backing.w/s.w-1e-6 && crop.y>=r.y*backing.h/s.h-1e-6);
        assert(crop.x+crop.w<=(r.x+r.w)*backing.w/s.w+1e-6);
        assert(crop.y+crop.h<=(r.y+r.h)*backing.h/s.h+1e-6);
    }
    SFSession ss={0};
    SFReset(&ss,uw,false,1600);
    SFOpen(&ss); assert(!ss.open && !SFVisible(&ss));
    ss.hasImage=true; SFOpen(&ss); assert(SFVisible(&ss));
    SFEdit(&ss,b,false); nearValue(ss.published.box.x,a.box.x);
    SFEdit(&ss,b,true); nearValue(ss.published.box.x,b.box.x);
    SFHide(&ss); SFEdit(&ss,a,true); assert(!SFVisible(&ss));
    SFShow(&ss); nearValue(ss.published.box.x,a.box.x);
    SFReset(&ss,(SFSize){800,600},true,1280);
    assert(ss.open && !SFVisible(&ss) && ss.draft.whole);
    SFShow(&ss); ss.hasImage=true; assert(!SFVisible(&ss));
    SFShow(&ss); assert(SFVisible(&ss));
    ss.hasImage=false; assert(!SFVisible(&ss));
    puts("PASS: 100,000 frame/resize/pixel cases, ultrawide and Retina mapping, privacy transitions");
    return 0;
}
