#include "AWPanel.h"
#include <string.h>

// The AW3926QW reports three layout IDs for three sources. The extras
// are 5-bit fields in clockwise window order. Keep all unused bits intact.
int AWCount(int mode) {
    switch (mode) {
        case AW_FULL: return 1;
        case AW_STACKR: case AW_STACKL: case AW_COLUMNS: return 3;
        case AW_INSET: case AW_LARGE: case AW_EQUAL: case AW_WIDER: case AW_WIDEL: return 2;
        default: return 0;
    }
}
bool AWKnownPort(int p) { return p==AW_DP || p==AW_USB || p==AW_H1 || p==AW_H2; }
uint8_t AWInput(AWState s,int i) {
    return i==0 ? (uint8_t)s.primary : (i==1 || i==2 ? (s.extra>>((i-1)*5))&31 : 0);
}
uint8_t AWHome(AWState s) {
    uint8_t port=s.primary>>8;
    // Prefer the sender reported by the AW39 over the default work Mac cable.
    return AWKnownPort(port) ? port : AW_USB;
}
bool AWValid(AWProfile p) {
    return AWCount(p.mode)>1 && AWKnownPort(p.input[0]) && AWKnownPort(p.input[1]) &&
        AWKnownPort(p.input[2]) && p.input[0]!=p.input[1] && p.input[1]!=p.input[2] && p.input[0]!=p.input[2];
}
AWProfile AWDefault(int i) {
    switch (i) {
        case 1: return (AWProfile){AW_EQUAL,{AW_DP,AW_USB,AW_H2}};
        case 2: return (AWProfile){AW_COLUMNS,{AW_DP,AW_USB,AW_H2}};
        case 3: return (AWProfile){AW_INSET,{AW_DP,AW_USB,AW_H2}};
        default: return (AWProfile){AW_STACKR,{AW_DP,AW_USB,AW_H2}};
    }
}
void AWAssign(AWProfile *p,int window,uint8_t port) {
    if (!p || window<0 || window>=AWCount(p->mode) || !AWKnownPort(port)) return;
    for (int i=0;i<3;i++) if (p->input[i]==port) { p->input[i]=p->input[window]; break; }
    p->input[window]=port;
}
uint32_t AWEncode(AWProfile p) {
    return ((uint32_t)p.mode<<16) | p.input[0]<<10 | p.input[1]<<5 | p.input[2];
}
AWProfile AWDecode(uint32_t bits,int i) {
    AWProfile p={(bits>>16)&255,{(bits>>10)&31,(bits>>5)&31,bits&31}};
    if (AWValid(p)) return p;
    if (i==0) return (AWProfile){AW_EQUAL,{AW_USB,AW_DP,AW_H2}};
    return AWDefault(i);
}
static uint16_t mask(int mode) {
    return AWCount(mode)==3 ? 1023 : AWCount(mode)==2 ? 31 : 0;
}
static bool includes(AWState s,int port) {
    for (int i=0;i<AWCount(s.mode);i++) if (AWInput(s,i)==port) return true;
    return false;
}
bool AWMatches(AWState a, AWState b) {
    return a.mode==b.mode && AWInput(a,0)==AWInput(b,0) && ((a.extra^b.extra)&mask(a.mode))==0;
}
bool AWRead(AWTransport io,AWState *out) {
    return io.read && io.read(io.context,out) && AWCount(out->mode) && AWKnownPort(AWInput(*out,0));
}
bool AWUSBReady(AWState state) {
    if (AWCount(state.mode)<2 || !includes(state,AW_DP) || !includes(state,AW_USB)) return false;
    for (int i=0;i<AWCount(state.mode);i++) {
        if (!AWKnownPort(AWInput(state,i))) return false;
        for (int j=0;j<i;j++) if (AWInput(state,i)==AWInput(state,j)) return false;
    }
    return true;
}
AWUSBResult AWUSBHandoff(AWTransport io, int (*probe)(void), AWState *out) {
    return AWUSBAtEdge(io,probe,out,NULL,NULL,NULL);
}
AWUSBResult AWUSBAtEdge(AWTransport io,int (*probe)(void),AWState *out,const AWState *expected,
    bool (*atEdge)(void *),void *context) {
    AWState before={0};
    if (!out || !io.wait || !io.set || !AWRead(io,&before)) return AW_USB_OFFLINE;
    *out=before;
    if (expected && !AWMatches(*expected,before)) return AW_USB_CANCELLED;
    if (!AWUSBReady(before)) return AW_USB_NEEDS_SPLIT;
    if (AWHome(before)!=AW_USB) return AW_USB_WRONG_HOST;
    // E7 reads return the persistent association, even after a successful
    // switch. Observe the local USB device instead. Never retry this action
    // or invoke the video engine's recovery path.
    int was=probe ? probe() : -1;
    if (expected && (was!=1 || !atEdge || !atEdge(context))) return AW_USB_CANCELLED;
    int sent=io.guardedUSB ? io.guardedUSB(was,probe,expected?atEdge:NULL,context) :
        io.set(io.context,AW_USB_SWITCH,AW_USB_TOGGLE);
    if (sent==AW_SKIP_DRIVE) return AW_USB_STORAGE;
    if (sent==AW_SKIP_UNKNOWN) return AW_USB_UNCHECKED;
    if (sent<0) return AW_USB_CANCELLED;
    int stable=0;
    // The hub took ~5.7 s to disappear from the PC. Allow up to 10 s for
    // enumeration on either host without delaying a quick handoff.
    for (int i=0;i<80 && stable<2;i++) {
        io.wait(was<0?350:125);
        if (was<0) break;
        int now=probe();
        stable=now>=0 && now!=was ? stable+1 : 0;
    }
    if (!AWRead(io,out)) return AW_USB_PICTURE_UNKNOWN;
    if (!AWMatches(before,*out)) return AW_USB_PICTURE_CHANGED;
    if (stable<2) return sent ? AW_USB_UNVERIFIED : AW_USB_REJECTED;
    return was ? AW_USB_RELEASED : AW_USB_RECEIVED;
}
static bool awaitValue(AWTransport io,AWState *s,int feature,uint16_t value,int mode) {
    for (int attempt=0;attempt<17;attempt++) {
        io.wait(attempt==0 ? (feature==AW_MODE?650:240) : (attempt<4?250:690));
        if (!AWRead(io,s)) continue;
        if (!feature) return true;
        if (s->mode!=mode) continue;
        if (feature==AW_MODE || (feature==AW_PRIMARY && AWInput(*s,0)==value) ||
            (feature==AW_EXTRA && !((s->extra^value)&mask(mode)))) return true;
    }
    return false;
}
static bool set(AWTransport io,AWState *s,int feature,uint16_t value) {
    if (!io.set || !io.wait) return false;
    int mode=feature==AW_MODE ? value : s->mode;
    if (feature==AW_MODE && !AWCount(value)) return false;
    if (feature==AW_PRIMARY && !AWKnownPort(value)) return false;
    if (feature==AW_EXTRA && (!AWKnownPort(value&31) || (AWCount(mode)==3 && !AWKnownPort((value>>5)&31)))) return false;
    return io.set(io.context,(uint8_t)feature,value) && awaitValue(io,s,feature,value,mode);
}
static bool extras(AWTransport io,AWState *s,AWState target) {
    if (s->mode!=target.mode || !target.mode) return false;
    int bits=mask(target.mode);
    uint16_t v=(s->extra&~bits)|(target.extra&bits);
    return s->extra==v || set(io,s,AW_EXTRA,v);
}
static bool move(AWTransport io,AWState *s,AWState target,uint8_t host) {
    if (AWMatches(*s,target)) return true;
    uint8_t primary=AWInput(target,0);
    bool newPair=s->mode!=target.mode;
    if (target.mode!=0) {
        if (s->mode!=target.mode && !set(io,s,AW_MODE,target.mode)) return false;
    }
    bool sideBySide=s->mode==AW_EQUAL || s->mode==AW_WIDER || s->mode==AW_WIDEL;
    if (sideBySide && AWInput(*s,0)!=primary &&
        (AWInput(*s,1)==primary || (target.mode && AWInput(target,1)==AWInput(*s,0)))) {
        // A temporary duplicate of the main source is ignored by the AW39.
        // Stage both sources, then exchange the two visible panes in one action.
        AWState pair=*s;
        pair.extra=(pair.extra&~31)|primary;
        if (pair.extra!=s->extra) newPair=true;
        if (!extras(io,s,pair) || AWInput(*s,1)!=primary || !io.wait || !io.set) return false;
        if (newPair && primary==AW_USB && target.mode!=AW_FULL) {
            io.wait(8000);
            if (!AWRead(io,s) || !AWMatches(*s,pair)) return false;
        }
        uint8_t prior=AWInput(*s,0);
        if (!io.set(io.context,AW_VIDEO_SWAP,AW_SWAP_PAIR) ||
            !awaitValue(io,s,AW_PRIMARY,primary,pair.mode) || AWInput(*s,1)!=prior) return false;
    } else if (AWInput(*s,0)!=primary) {
        if (s->mode==0 && primary!=host) return false;
        if (!set(io,s,AW_PRIMARY,primary)) return false;
    }
    if (!target.mode) {
        if (s->mode!=0 && !set(io,s,AW_MODE,0)) return false;
    } else if (!extras(io,s,target)) return false;
    return AWMatches(*s,target);
}
AWChange AWApply(AWTransport io,AWProfile p,bool full) {
    AWChange change={.result=AW_UNAVAILABLE};
    if (!AWRead(io,&change.before)) return change;
    uint8_t host=AWHome(change.before);
    AWState want={0,host,change.before.extra};
    if (!full) {
        if (!AWValid(p)) {change.result=AW_INVALID; return change;}
        want.mode=p.mode; want.primary=p.input[0];
        int bits=mask(p.mode);
        want.extra=(want.extra&~bits)|((p.input[1]|p.input[2]<<5)&bits);
        if (!includes(want,host)) {change.result=AW_NOHOST; return change;}
        if (AWMatches(change.before,want)) {want.mode=0; want.primary=host;}
    }
    change.after=change.before;
    if (move(io,&change.after,want,host)) {
        change.result=AW_OK;
        change.changed=!AWMatches(change.before,change.after);
    } else {
        change.result=AW_FAILED;
        if (io.wait && awaitValue(io,&change.after,0,0,0) && move(io,&change.after,change.before,host))
            change.result=AW_RECOVERED;
    }
    return change;
}
AWChange AWUndo(AWTransport io,AWChange previous) {
    AWChange change={.result=AW_UNAVAILABLE};
    if (!io.wait || !awaitValue(io,&change.before,0,0,0)) return change;
    change.after=change.before;
    if (AWMatches(change.before,previous.before)) {change.result=AW_OK;return change;}
    if (!AWMatches(change.before,previous.after)) {change.result=AW_CHANGED;return change;}
    if (move(io,&change.after,previous.before,AWHome(change.before))) {change.result=AW_OK;change.changed=true;}
    else change.result=AW_FAILED;
    return change;
}

bool AWPlausibleEDID(const uint8_t *b, size_t size) {
    const uint8_t header[]={0,255,255,255,255,255,255,0,0x10,0xAC};
    if (!b || size<128 || memcmp(b,header,sizeof(header))) return false;
    unsigned checksum=0;
    for (int i=0;i<128;i++) checksum+=b[i];
    if (checksum%256) return false;
    for (int off=54;off<=108;off+=18) {
        if (b[off] || b[off+1] || b[off+2] || b[off+3]!=252) continue;
        const uint8_t *name=b+off+5;
        if (!memcmp(name,"AW3926QW",8) && (name[8]=='\n'||name[8]==' '||name[8]==0)) return true;
    }
    return false;
}
size_t AWRequest(uint8_t *b,uint8_t code,bool write,uint16_t value) {
    if (code!=AW_PRIMARY && code!=AW_MODE && code!=AW_EXTRA && code!=AW_USB_SWITCH && code!=AW_VIDEO_SWAP) return 0;
    if (code==AW_VIDEO_SWAP && (!write || value!=AW_SWAP_PAIR)) return 0;
    if (code==AW_USB_SWITCH && write && value!=AW_USB_TOGGLE) return 0;
    size_t n=write?6:4;
    b[0]=write?0x84:0x82; b[1]=write?3:1; b[2]=code;
    if (write) {b[3]=value>>8; b[4]=value&255;}
    uint8_t check=0x6e^0x51;
    for (size_t i=0;i<n-1;i++) check^=b[i];
    b[n-1]=check;
    return n;
}
bool AWReply(const uint8_t *b,size_t length,uint8_t feature,uint16_t *value) {
    if (!b || length<11 || b[0]!=0x6e || (b[1]!=0x88&&b[1]!=0x51) || b[2]!=2 || b[3]!=0 || b[4]!=feature) return false;
    uint8_t check=0x50^0x6e^0x88;
    for (int i=2;i<10;i++) check^=b[i];
    if (check!=b[10]) return false;
    *value=(uint16_t)(b[8]<<8|b[9]);
    return true;
}
