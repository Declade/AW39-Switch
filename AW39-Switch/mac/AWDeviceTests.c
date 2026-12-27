// Exercise the real transport without looking up Apple services or opening a display.
#define AW_DEVICE_TESTS 1
#include "AWDevice.c"
#ifdef NDEBUG
#undef NDEBUG
#endif
#include <assert.h>
#include <stdio.h>

static struct {
    Entry count,cursor,internal;
    int targets,opened,closed,get,set,malformed,unsupported;
    uint32_t chip;
    uint8_t last;
    uint16_t mapping;
    bool usbSearch,hasHub,duplicate,refuseUSB,keyboard,mouse;
    bool interfaces,blocks,scanFailure;
    int storage,entries;
    int32_t hubProduct;
    AWState state;
    unsigned char handles[5];
} sim;

static Ref matching(const char *className) {
    sim.usbSearch=!strcmp(className,"IOUSBHostDevice");
    sim.interfaces=!strcmp(className,"IOUSBHostInterface");
    sim.blocks=!strcmp(className,"IOBlockStorageDevice");
    assert(sim.usbSearch || sim.interfaces || sim.blocks || !strcmp(className,"DCPAVServiceProxy"));
    return &sim;
}
static Status list(Entry port,Ref match,Entry *iterator) {
    assert(!port && match==&sim);
    if (sim.scanFailure && sim.interfaces) return 1;
    sim.cursor=0;
    *iterator=1000;
    sim.entries++;
    return 0;
}
static Entry next(Entry iterator) {
    assert(iterator==1000);
    if (++sim.cursor>(sim.blocks ? (Entry)(sim.storage==3) : sim.count)) return 0;
    sim.entries++;
    return sim.cursor;
}
static Status releaseEntry(Entry entry) { assert(entry>0); assert(sim.entries>0); sim.entries--; return 0; }
static Status parent(Entry node,const char *plane,Entry *out) {
    assert(!strcmp(plane,"IOService"));
    if (node>=200) return 1;
    *out=node+100; sim.entries++; return 0;
}
static Ref property(Entry node,Ref key,const void *allocator,uint32_t flags) {
    assert(!allocator && flags==0);
    if (sim.usbSearch || sim.interfaces || sim.blocks) {
        static int32_t realtek=0x0bda,other=0x1234,mass=8,hid=3;
        if (node>=100) {
            if (!strcmp(key,"idVendor")) return node>=200?&realtek:&other;
            assert(!strcmp(key,"idProduct"));
            return &sim.hubProduct;
        }
        if (!strcmp(key,"bInterfaceClass")) return sim.storage==1 && node==2?&mass:&hid;
        if (!strcmp(key,"bDeviceClass")) return sim.storage==2 && node==2?&mass:&hid;
    }
    if (sim.usbSearch) {
        static int32_t vendor=0x187c,product=0x1021,other=0x1020;
        static int32_t logi=0x046d,g915=0xc547,razer=0x1532,basilisk=0x00b9;
        if (node==2 && sim.keyboard) return !strcmp(key,"idVendor") ? &logi : &g915;
        if (node==3 && sim.mouse) return !strcmp(key,"idVendor") ? &razer : &basilisk;
        if (!strcmp(key,"idVendor")) return &vendor;
        assert(!strcmp(key,"idProduct"));
        return (node==1 && sim.hasHub) || (node==2 && sim.duplicate) ? &product : &other;
    }
    if (!strcmp(key,"Location")) return node==sim.internal?"Embedded":"External";
    assert(node>100 && !strcmp(key,"EPICProviderClass"));
    return sim.chip==0xb7?"AppleDCPMCDP29XX":"Other";
}
static Ref create(const void *allocator,Entry node) {
    assert(!allocator && node<5 && node!=sim.internal);
    sim.opened++;
    return &sim.handles[node];
}
static void release(Ref obj) {
    for (int i=1;i<=4;i++) if (obj==&sim.handles[i]) sim.closed++;
}
static Ref mockString(const void *allocator,const char *s,uint32_t encoding) {
    assert(!allocator && encoding==0x0600);
    return (Ref)s;
}
static unsigned long typeID(Ref obj) { assert(obj); return 7; }
static unsigned long stringID(void) { return 7; }
static unsigned char numberValue(Ref value,long type,void *out) {
    assert(type==3); *(int32_t*)out=*(int32_t*)value; return 1;
}
static long compare(Ref lhs,Ref rhs,unsigned long flags) { assert(flags==0); return strcmp(lhs,rhs); }

static void edid(uint8_t *b,int target) {
    memset(b,0,128);
    memset(b+1,255,6);
    b[8]=0x10; b[9]=0xac; b[10]=0xf9; b[11]=0xa2;
    b[75]=0xfc;
    memcpy(b+77,target?"AW3926QW\n    ":"AW3423DW\n    ",13);
    for (int i=0;i<127;i++) b[127]-=b[i];
}
static uint16_t *value(uint8_t feature) {
    if (feature==0x60) return &sim.state.primary;
    if (feature==0xe9) return &sim.state.mode;
    if (feature==0xe7) return &sim.mapping;
    assert(feature==0xe8);
    return &sim.state.extra;
}
static Status receive(Ref port,uint32_t chip,uint32_t address,void *raw,uint32_t length) {
    uint8_t *b=raw;
    if (chip==0x50) {
        assert(!address && length==128);
        int target=0;
        for (int i=0;i<sim.targets;i++) if (port==&sim.handles[i+1]) target=1;
        edid(b,target);
        return 0;
    }
    assert(port==&sim.handles[1] && address==0x51 && chip==sim.chip && length==12 && sim.last);
    uint16_t v=*value(sim.last);
    b[0]=0x6e;b[1]=0x88;b[2]=2;b[3]=sim.unsupported;b[4]=sim.last;
    b[5]=0;b[6]=0;b[7]=255;b[8]=v>>8;b[9]=v&255;
    b[10]=0x50;
    for (int i=0;i<10;i++) b[10]^=b[i];
    if (sim.malformed>0) { b[10]^=1;sim.malformed--; }
    return 0;
}
static Status send(Ref port,uint32_t chip,uint32_t address,void *raw,uint32_t length) {
    uint8_t *b=raw;
    assert(port==&sim.handles[1] && address==0x51 && chip==sim.chip && sim.targets==1);
    uint8_t checksum=0x6e^0x51;
    for (uint32_t i=0;i<length;i++) checksum^=b[i];
    assert(checksum==0);
    if (length==4) {
        assert(b[0]==0x82 && b[1]==1);
        sim.get++; sim.last=b[2]; return 0;
    }
    assert(length==6 && b[0]==0x84 && b[1]==3);
    sim.set++;
    uint16_t v=b[3]<<8|b[4];
    if (b[2]==0xe7) {
        assert(sim.last==0xe7 && v==0xff00);
        if (sim.refuseUSB) return 1;
        sim.hasHub=!sim.hasHub;
        return 0;
    }
    if (b[2]==0xe5) {
        assert(v==0xf010 && sim.state.mode==AW_EQUAL);
        uint16_t prev=sim.state.primary&255;
        sim.state.primary=(sim.state.primary&0xff00)|(sim.state.extra&31);
        sim.state.extra=(sim.state.extra&~31)|prev;
        return 0;
    }
    if (b[2]==0x60) v|=0x1200;
    *value(b[2])=v;
    return 0;
}
static bool turnBack(void *count) {return ++*(int*)count==1;}
static bool stillAtEdge(void *count) {++*(int*)count;return true;}
int main(void) {
    AWTransport io=AWMacTransport();
    AWState state;
    assert(!AWRead(io,&state));
    assert(AWMacHub()==-1 && AWMacStorage()==-1 && AWMacDevices().keyboard==-1 && AWMacDevices().mouse==-1);
    assert(strstr(AWConnectionHint(),"Apple silicon"));
    api=(AVBindings){matching,list,next,releaseEntry,parent,property,create,receive,send,
        mockString,typeID,stringID,compare,release,true,stringID,numberValue};
    sim.count=3;sim.internal=3;sim.chip=0x37;
    assert(AWMacHub()==0);
    sim.hasHub=sim.duplicate=true;
    assert(AWMacHub()==-1);
    sim.duplicate=false;
    assert(AWMacHub()==1);
    api.ready=false;
    for (int mask=0;mask<4;mask++) {
        sim.keyboard=(mask&1)!=0; sim.mouse=(mask&2)!=0;
        AWUSBDevices devices=AWMacDevices();
        assert(devices.hub==1 && devices.keyboard==sim.keyboard && devices.mouse==sim.mouse);
    }
    api.ready=true;
    assert(!AWRead(io,&state) && sim.opened==sim.closed && !sim.get && !sim.set);
    sim.targets=2;
    assert(!AWRead(io,&state) && sim.opened==sim.closed && !sim.get && !sim.set);
    assert(strstr(AWConnectionHint(),"Multiple"));
    sim.targets=1;
    sim.unsupported=1;
    assert(AWApply(io,AWDefault(0),false).result==AW_UNAVAILABLE && !sim.set);
    sim.unsupported=0;sim.malformed=3;
    assert(AWApply(io,AWDefault(0),false).result==AW_UNAVAILABLE && !sim.set);
    for (int bridge=0;bridge<2;bridge++) {
        sim.chip=bridge?0xb7:0x37;
        sim.state=(AWState){AW_EQUAL,0x120f,0x6e52};
        sim.malformed=2;
        AWChange test=AWApply(io,AWDefault(0),false);
        assert(test.result==AW_OK && test.after.mode==0x31 && test.after.primary==0x120f && test.after.extra==0x6e5b);
        assert(AWUndo(io,test).result==AW_OK && AWMatches(sim.state,test.before));
        AWChange home=AWApply(io,AWDefault(0),true);
        assert(home.result==AW_OK && home.after.mode==0 && home.after.primary==0x1212);
        int usbStart=sim.set;
        sim.mapping=0x1500;
        sim.state=(AWState){AW_STACKR,0x1b0f,0x6e5b};
        AWState before=sim.state;
        int checks=0;
        for (sim.storage=1;sim.storage<=3;sim.storage++) {
            sim.hubProduct=0x1234;
            assert(AWMacStorage()==0 && !sim.entries);
            for (int fast=0;fast<2;fast++) {
                sim.hubProduct=fast ? 0x0409 : 0x5409;
                assert(AWMacStorage()==1 && !sim.entries);
                assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_STORAGE);
                assert(AWUSBAtEdge(io,AWMacHub,&state,&before,stillAtEdge,&checks)==AW_USB_STORAGE);
                assert(!setPanel(NULL,AW_USB_SWITCH,AW_USB_TOGGLE));
                assert(AWMatches(before,state) && sim.hasHub && sim.set==usbStart && !sim.entries);
            }
        }
        sim.storage=0;
        sim.scanFailure=true;
        assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_UNCHECKED);
        assert(AWUSBAtEdge(io,AWMacHub,&state,&before,stillAtEdge,&checks)==AW_USB_UNCHECKED);
        assert(sim.hasHub && sim.set==usbStart && !sim.entries);
        sim.scanFailure=false;
        assert(AWMacStorage()==0);
        assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_RELEASED && !sim.hasHub && sim.set==usbStart+1);
        assert(AWMatches(before,state) && sim.mapping==0x1500);
        assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_RECEIVED && sim.hasHub && sim.set==usbStart+2);
        sim.refuseUSB=true;
        assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_REJECTED && sim.set==usbStart+3);
        sim.refuseUSB=false;
        sim.unsupported=1;
        assert(!setPanel(NULL,0xe7,0xff00) && sim.set==usbStart+3);
        sim.unsupported=0;
        assert(!setPanel(NULL,0xe7,0xff01) && !setPanel(NULL,0xe7,0x1500) && sim.set==usbStart+3);
        checks=0;
        assert(AWUSBAtEdge(io,AWMacHub,&state,&before,turnBack,&checks)==AW_USB_CANCELLED);
        assert(checks==2 && sim.set==usbStart+3 && sim.hasHub);
        checks=0;
        assert(AWUSBAtEdge(io,AWMacHub,&state,&before,stillAtEdge,&checks)==AW_USB_RELEASED);
        assert(checks==2 && sim.set==usbStart+4 && !sim.hasHub);
        assert(AWUSBHandoff(io,AWMacHub,&state)==AW_USB_RECEIVED && sim.hasHub);
        assert(AWMatches(before,state) && sim.mapping==0x1500);
        assert(sim.opened==sim.closed);
    }
    int writes=sim.set;
    assert(!setPanel(NULL,0x10,0x2a) && !setPanel(NULL,0xe9,0x39) && !setPanel(NULL,0x60,0x10));
    assert(sim.set==writes && sim.opened==sim.closed && !sim.entries);
    printf("PASS: mock Apple transport, two I2C routes, %d GETs, %d SETs, USB storage guards, hub and toggle, identity and port checks, recovery, %d balanced handles\n",
        sim.get,sim.set,sim.closed);
    return 0;
}
