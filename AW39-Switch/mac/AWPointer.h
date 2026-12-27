#pragma once
#include "AWPanel.h"

// Screen-local coordinates in points, with the origin at the top left.
enum { AW_EDGE_NONE, AW_EDGE_LEFT, AW_EDGE_RIGHT, AW_EDGE_TOP, AW_EDGE_BOTTOM, AW_EDGE_INSET };
typedef struct { int side; double first,last; } AWBorder;
typedef struct { double x,y; } AWPoint;
typedef struct { int l,t,r,b; } AWCell;
typedef struct {
    bool armed;
    AWPoint prior;
    double quietUntil,previous;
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
static inline double AWDistance(AWBorder edge,AWPoint p,double w,double h) {
    return edge.side==AW_EDGE_LEFT?p.x:edge.side==AW_EDGE_RIGHT?w-1-p.x:
           edge.side==AW_EDGE_TOP?p.y:h-1-p.y;
}
static inline bool AWInLane(AWBorder edge,AWPoint p,double w,double h) {
    bool horizontal=edge.side==AW_EDGE_TOP || edge.side==AW_EDGE_BOTTOM;
    double along=horizontal?p.x/w:p.y/h;
    double margin=(edge.last-edge.first)*.1;
    return along>=edge.first+margin && along<edge.last-margin;
}
static inline bool AWAtBorder(AWBorder edge,AWPoint p,double w,double h) {
    if (!edge.side || w<160 || h<160) return false;
    if (edge.side==AW_EDGE_INSET) {
        return ((p.x<=1 || p.x>=w-2) && p.y>=h*.1 && p.y<h*.9) ||
               ((p.y<=1 || p.y>=h-2) && p.x>=w*.1 && p.x<w*.9);
    }
    return AWDistance(edge,p,w,h)<=1 && AWInLane(edge,p,w,h);
}
static inline bool AWCrossedFrom(AWBorder edge,AWPoint from,AWPoint to,double w,double h) {
    if (from.x<0 || from.y<0 || from.x>=w || from.y>=h || !AWAtBorder(edge,to,w,h)) return false;
    if (edge.side==AW_EDGE_INSET) {
        edge.side=to.x<=1?AW_EDGE_LEFT:to.x>=w-2?AW_EDGE_RIGHT:to.y<=1?AW_EDGE_TOP:AW_EDGE_BOTTOM;
    }
    double before=AWDistance(edge,from,w,h),after=AWDistance(edge,to,w,h);
    if (before<=1) return false;
    double f=before/(before-(after<0?after:0));
    AWPoint at={from.x+(to.x-from.x)*f,from.y+(to.y-from.y)*f};
    return AWInLane(edge,at,w,h);
}
static inline bool AWMaySend(AWBorder edge,AWPoint p,double w,double h,double age,bool blocked) {
    return !blocked && age>=0 && age<=1.2 && AWAtBorder(edge,p,w,h);
}
static inline AWPoint AWLanding(AWBorder edge,double w,double h) {
    double mid=(edge.first+edge.last)/2;
    double depth=(edge.side==AW_EDGE_TOP || edge.side==AW_EDGE_BOTTOM?h:w)/12.0;
    depth=depth<48?48:depth>160?160:depth;
    return (AWPoint){edge.side==AW_EDGE_LEFT?depth:edge.side==AW_EDGE_RIGHT?w-depth-1:w*mid,
                     edge.side==AW_EDGE_TOP?depth:edge.side==AW_EDGE_BOTTOM?h-depth-1:h*mid};
}
static inline void AWResetCrossing(AWCrossing *watch,double now,double delay) {
    watch->armed=false;
    if (watch->quietUntil<now+delay) watch->quietUntil=now+delay;
}
static inline bool AWCross(AWCrossing *watch,AWBorder edge,AWPoint p,double w,double h,double now,bool blocked) {
    if (now-watch->previous>.30 || now<watch->previous) AWResetCrossing(watch,now,0);
    watch->previous=now;
    if (blocked || !edge.side || w<160 || h<160) {AWResetCrossing(watch,now,0);return false;}
    if (now<watch->quietUntil) return false;
    // Start the live monitor read at the crossing. Confirm intent again
    // after that read, including when the pointer entered a laptop screen.
    bool crossed=watch->armed && AWCrossedFrom(edge,watch->prior,p,w,h);
    watch->prior=p;
    if (crossed) {AWResetCrossing(watch,now,.32);return true;}
    if (p.x<0 || p.y<0 || p.x>=w || p.y>=h) watch->armed=false;
    else if (p.x>=36 && p.x<w-36 && p.y>=36 && p.y<h-36) watch->armed=true;
    return false;
}
