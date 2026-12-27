#include "Frame.h"
#include <math.h>

static const double ratio = 16.0 / 9.0;
static double clamp(double n, double lo, double hi) { return fmin(hi, fmax(lo, n)); }
static double widthFor(double wanted, double limit) {
    return clamp(wanted, fmin(320, limit), limit);
}
SFPoint SFCenter(SFRect r) { return (SFPoint){r.x + r.w/2, r.y + r.h/2}; }
SFRect SFFit(SFSize src, SFRect b) {
    if (src.w <= 0 || src.h <= 0 || b.w <= 0 || b.h <= 0) return (SFRect){0};
    double k = fmin(b.w/src.w, b.h/src.h), w = src.w*k, h = src.h*k;
    return (SFRect){b.x + (b.w-w)/2, b.y + (b.h-h)/2, w, h};
}
SFSelection SFWhole(SFSize s) {
    return (SFSelection){{0, 0, s.w, s.h}, true};
}
SFSelection SFFrame(SFSize s, SFPoint center, double width) {
    double w = widthFor(width, fmin(s.w, s.h*ratio)), h = w/ratio;
    return (SFSelection){{clamp(center.x-w/2, 0, s.w-w),
                          clamp(center.y-h/2, 0, s.h-h), w, h}, false};
}
SFSelection SFResize(SFSize s, SFPoint fixed, SFPoint cursor, int sx, int sy) {
    // Project the pointer onto the 16:9 diagonal, keeping the other corner fixed.
    double dx = (cursor.x-fixed.x)*sx, dy = (cursor.y-fixed.y)*sy;
    double limit = fmin(sx>0 ? s.w-fixed.x : fixed.x,
                        (sy>0 ? s.h-fixed.y : fixed.y)*ratio);
    double w = widthFor(round((dx+dy/ratio)/(1+1/(ratio*ratio))), limit);
    return (SFSelection){{fixed.x+(sx<0 ? -w : 0), fixed.y+(sy<0 ? -w/ratio : 0),
                          w, w/ratio}, false};
}
SFRect SFPixels(SFSize s, SFRect box, SFSize px) {
    if (s.w<=0 || s.h<=0 || px.w<1 || px.h<1) return (SFRect){0};
    // Round edges inward so the slice never borrows a pixel from outside the selection.
    double x = clamp(ceil(box.x*px.w/s.w-1e-7), 0, px.w-1);
    double y = clamp(ceil(box.y*px.h/s.h-1e-7), 0, px.h-1);
    double right = clamp(floor((box.x+box.w)*px.w/s.w+1e-7), x+1, px.w);
    double bottom = clamp(floor((box.y+box.h)*px.h/s.h+1e-7), y+1, px.h);
    return (SFRect){x, y, right-x, bottom-y};
}
SFRect SFWindowArea(SFRect r, double scale, double fit, SFSize px, SFSize *logical) {
    SFRect whole={0,0,px.w,px.h};
    if (!(r.w>0 && r.h>0)) return whole;
    if (!(scale>0)) scale=1;
    if (!(fit>0)) fit=1;
    // Accept point and pixel representations. Allow a small rounding
    // difference, then clip to the stream dimensions before cropping.
    double k=(r.w*scale>px.w+2 || r.h*scale>px.h+2) ? 1 : scale;
    double w=fmin(px.w,round(r.w*k)), h=fmin(px.h,round(r.h*k));
    if (!(w>0 && h>0)) return whole;
    *logical=(SFSize){fmax(1,round(w/(scale*fit))), fmax(1,round(h/(scale*fit)))};
    return (SFRect){clamp(round(r.x*k),0,px.w-w),clamp(round(r.y*k),0,px.h-h),w,h};
}
SFRect SFOnDisplay(SFSize s, SFRect b, SFRect d) {
    return (SFRect){d.x + d.w*b.x/s.w, d.y + d.h*(1-(b.y+b.h)/s.h),
                    d.w*b.w/s.w, d.h*b.h/s.h};
}
double SFGain(SFSize s, SFSelection f) {
    return fmax(s.w, s.h*ratio) / fmax(f.box.w, f.box.h*ratio);
}

void SFReset(SFSession *s, SFSize size, bool whole, double width) {
    bool open = s->open;
    SFSelection f = SFWhole(size);
    if (!whole) f = SFFrame(size, SFCenter(f.box), width);
    *s = (SFSession){.size=size, .draft=f, .published=f, .open=open, .hidden=open};
}
void SFEdit(SFSession *s, SFSelection next, bool commit) {
    s->draft = next;
    if (commit && !s->hidden) s->published = next;
}
void SFOpen(SFSession *s) {
    if (!s->hasImage) return;
    s->open = true;
    SFShow(s);
}
void SFHide(SFSession *s) { if (s->open) s->hidden = true; }
void SFShow(SFSession *s) {
    if (s->open && s->hasImage) {
        s->published = s->draft;
        s->hidden = false;
    }
}
bool SFVisible(const SFSession *s) {
    return s->open && s->hasImage && !s->hidden;
}
