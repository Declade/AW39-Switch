#pragma once
#include "AWPanel.h"

// Screen-local coordinates in points, with the origin at the top left.
enum { AW_EDGE_NONE, AW_EDGE_LEFT, AW_EDGE_RIGHT, AW_EDGE_TOP, AW_EDGE_BOTTOM, AW_EDGE_INSET };
typedef struct { int side; double first,last; } AWBorder;
typedef struct { double x,y; } AWPoint;
typedef struct { int l,t,r,b; } AWCell;
typedef struct {
    bool armed,previousInside,pending;
    double entry,quietUntil,previous;
} AWCrossing;

static inline AWCell AWPane(int mode,int i) {
    if (mode==AW_STACKR || mode==AW_STACKL) {
        bool right=mode==AW_STACKR;
        if (!i) return (AWCell){right?0:6,0,right?6:12,12};
        int top=(i==1)==right?0:6;
        return (AWCell){right?6:0,top,right?12:6,top+6};
    }
    if (mode==AW_COLUMNS) return (AWCell){i*4,0,i*4+4,12};
    int split=mode==AW_WIDEL?9:mode==AW_WIDER?3:6;
    return (AWCell){i?split:0,0,i?12:split,12};
}
static inline AWBorder AWMacBorder(AWState state) {
    if (!AWUSBReady(state) || AWHome(state)!=AW_USB) return (AWBorder){0};
    if (state.mode==AW_INSET || state.mode==AW_LARGE)
        return AWInput(state,1)==AW_USB ? (AWBorder){AW_EDGE_INSET,0,1} : (AWBorder){0};
    AWCell mac={0},pc={0};
    for (int i=0;i<AWCount(state.mode);i++) {
        if (AWInput(state,i)==AW_USB) mac=AWPane(state.mode,i);
        if (AWInput(state,i)==AW_DP) pc=AWPane(state.mode,i);
    }
    int top=pc.t>mac.t?pc.t:mac.t,bottom=pc.b<mac.b?pc.b:mac.b;
    if (top<bottom && (pc.r==mac.l || pc.l==mac.r))
        return (AWBorder){pc.r==mac.l?AW_EDGE_LEFT:AW_EDGE_RIGHT,
            (top-mac.t)/(double)(mac.b-mac.t),(bottom-mac.t)/(double)(mac.b-mac.t)};
    int left=pc.l>mac.l?pc.l:mac.l,right=pc.r<mac.r?pc.r:mac.r;
    if (left<right && (pc.b==mac.t || pc.t==mac.b))
        return (AWBorder){pc.b==mac.t?AW_EDGE_TOP:AW_EDGE_BOTTOM,
            (left-mac.l)/(double)(mac.r-mac.l),(right-mac.l)/(double)(mac.r-mac.l)};
    return (AWBorder){0};
}
static inline bool AWAtBorder(AWBorder edge,AWPoint p,double w,double h) {
    if (!edge.side || w<160 || h<160) return false;
    bool horizontal=edge.side==AW_EDGE_TOP || edge.side==AW_EDGE_BOTTOM;
    double along=horizontal?p.x/w:p.y/h;
    double margin=(edge.last-edge.first)*.1;
    if (edge.side==AW_EDGE_INSET) {
        bool side=(p.x<=3 || p.x>=w-4) && p.x>=-240 && p.x<=w+240 && p.y>=h*.1 && p.y<h*.9;
        bool end=(p.y<=3 || p.y>=h-4) && p.y>=-240 && p.y<=h+240 && p.x>=w*.1 && p.x<w*.9;
        return side || end;
    }
    double dist=edge.side==AW_EDGE_LEFT?p.x:edge.side==AW_EDGE_RIGHT?w-1-p.x:
                edge.side==AW_EDGE_TOP?p.y:h-1-p.y;
    return dist<=3 && dist>=-480 && along>=edge.first+margin && along<edge.last-margin;
}
static inline AWPoint AWLanding(AWBorder edge,double w,double h) {
    double mid=(edge.first+edge.last)/2;
    return (AWPoint){edge.side==AW_EDGE_LEFT?64:edge.side==AW_EDGE_RIGHT?w-65:w*mid,
                     edge.side==AW_EDGE_TOP?64:edge.side==AW_EDGE_BOTTOM?h-65:h*mid};
}
static inline void AWResetCrossing(AWCrossing *watch,double now,double delay) {
    watch->armed=watch->pending=watch->previousInside=false;
    if (watch->quietUntil<now+delay) watch->quietUntil=now+delay;
}
static inline bool AWCross(AWCrossing *watch,AWBorder edge,AWPoint p,double w,double h,double now,bool blocked) {
    if (now-watch->previous>.30 || now<watch->previous) AWResetCrossing(watch,now,0);
    watch->previous=now;
    if (blocked || !edge.side || w<160 || h<160) {AWResetCrossing(watch,now,0);return false;}
    if (now<watch->quietUntil) return false;
    if (p.x>=36 && p.x<w-36 && p.y>=36 && p.y<h-36) {
        watch->armed=watch->previousInside=true;watch->pending=false;return false;
    }
    if (!AWAtBorder(edge,p,w,h)) {
        watch->previousInside=p.x>=0 && p.x<w && p.y>=0 && p.y<h;
        if (!watch->previousInside) watch->armed=false;
        watch->pending=false;return false;
    }
    if (!watch->armed || (!watch->pending && !watch->previousInside)) return false;
    if (!watch->pending) {watch->pending=true;watch->entry=now;}
    if (now-watch->entry<.16) return false;
    AWResetCrossing(watch,now,1.5);
    return true;
}
