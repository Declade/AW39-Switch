// Apple silicon DDC transport. See THIRD-PARTY.txt for attribution.
// These interfaces have no stable public Mac SDK contract. Resolve the
// optional IOAVService calls at runtime so capture never depends on them.
#include "AWPanel.h"
#include <string.h>
#ifndef AW_DEVICE_TESTS
#include <dlfcn.h>
#include <unistd.h>
#include <pthread.h>
#endif

typedef void *Ref;
typedef uint32_t Entry;
typedef int32_t Status;
typedef struct {
    Ref (*matching)(const char *);
    Status (*list)(Entry,Ref,Entry *);
    Entry (*next)(Entry);
    Status (*releaseEntry)(Entry);
    Status (*parent)(Entry,const char *,Entry *);
    Ref (*copyProperty)(Entry,Ref,const void *,uint32_t);
    Ref (*create)(const void *,Entry);
    Status (*receive)(Ref,uint32_t,uint32_t,void *,uint32_t);
    Status (*send)(Ref,uint32_t,uint32_t,void *,uint32_t);
    Ref (*string)(const void *,const char *,uint32_t);
    unsigned long (*typeID)(Ref);
    unsigned long (*stringID)(void);
    long (*compare)(Ref,Ref,unsigned long);
    void (*release)(Ref);
    bool ready;
    unsigned long (*numberID)(void);
    unsigned char (*numberValue)(Ref,long,void *);
} AVBindings;
typedef struct { Ref av; uint32_t chip; } Sink;
static AVBindings api;
// Diagnostics belong to the thread performing the operation. No identifying
// display data or capture information is written to the preferences or a log.
static _Thread_local const char *reason;
const char *AWConnectionHint(void) {return reason ? reason : "Check the connection and the AW39 image mode.";}
#ifndef AW_DEVICE_TESTS
static pthread_once_t once=PTHREAD_ONCE_INIT;
static void load(void) {
#if defined(__arm64__) || defined(__aarch64__)
    void *io=dlopen("/System/Library/Frameworks/IOKit.framework/IOKit",RTLD_LAZY|RTLD_LOCAL);
    void *cf=dlopen("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",RTLD_LAZY|RTLD_LOCAL);
    void *core=dlopen("/System/Library/Frameworks/CoreDisplay.framework/CoreDisplay",RTLD_LAZY|RTLD_LOCAL);
    if (!io || !cf) return;
#define LOAD(dst,library,name) do { api.dst=dlsym(library,name); if (!api.dst) return; } while(0)
    LOAD(matching,io,"IOServiceMatching");
    LOAD(list,io,"IOServiceGetMatchingServices");
    LOAD(next,io,"IOIteratorNext");
    LOAD(releaseEntry,io,"IOObjectRelease");
    LOAD(parent,io,"IORegistryEntryGetParentEntry");
    LOAD(copyProperty,io,"IORegistryEntryCreateCFProperty");
    LOAD(string,cf,"CFStringCreateWithCString");
    LOAD(typeID,cf,"CFGetTypeID");
    LOAD(stringID,cf,"CFStringGetTypeID");
    LOAD(compare,cf,"CFStringCompare");
    LOAD(release,cf,"CFRelease");
    api.numberID=dlsym(cf,"CFNumberGetTypeID");
    api.numberValue=dlsym(cf,"CFNumberGetValue");
#undef LOAD
#define AV(dst,name) do { api.dst=dlsym(io,name); if (!api.dst && core) api.dst=dlsym(core,name); if (!api.dst) return; } while(0)
    AV(create,"IOAVServiceCreateWithService");
    AV(receive,"IOAVServiceReadI2C");
    AV(send,"IOAVServiceWriteI2C");
#undef AV
    api.ready=true;
#endif
}
static void initAPI(void) { pthread_once(&once,load); }
static void delayUS(unsigned us) { usleep(us); }
#else
static void initAPI(void) {}
static void delayUS(unsigned us) { (void)us; }
#endif
static bool propertyEquals(Entry entry,const char *name,const char *value) {
    Ref key=api.string(NULL,name,0x0600);
    Ref expected=api.string(NULL,value,0x0600);
    Ref actual=key?api.copyProperty(entry,key,NULL,0):NULL;
    bool same=actual && expected && api.typeID(actual)==api.stringID() && !api.compare(actual,expected,0);
    if (actual) api.release(actual);
    if (expected) api.release(expected);
    if (key) api.release(key);
    return same;
}
static int32_t usbNumber(Entry node,const char *name) {
    Ref key=api.string(NULL,name,0x0600);
    Ref property=key?api.copyProperty(node,key,NULL,0):NULL;
    int32_t number=0;
    // kCFNumberSInt32Type = 3
    bool valid=property && api.typeID(property)==api.numberID() && api.numberValue(property,3,&number);
    if (property) api.release(property);
    if (key) api.release(key);
    return valid ? number : -1;
}
AWUSBDevices AWMacDevices(void) {
    initAPI();
    // USB enumeration is independent of the optional IOAVService video API.
    AWUSBDevices devices={-1,-1,-1};
    if (!api.numberID || !api.numberValue) return devices;
    Entry iterator=0,node=0;
    Ref match=api.matching("IOUSBHostDevice");
    if (!match || api.list(0,match,&iterator)!=0 || !iterator) return devices;
    devices=(AWUSBDevices){0};
    while ((node=api.next(iterator))) {
        int32_t vendor=usbNumber(node,"idVendor");
        if (vendor==0x187c && usbNumber(node,"idProduct")==0x1021) devices.hub++;
        if (vendor==0x046d && usbNumber(node,"idProduct")==0xc547) devices.keyboard=1;
        if (vendor==0x1532 && usbNumber(node,"idProduct")==0x00b9) devices.mouse=1;
        api.releaseEntry(node);
    }
    api.releaseEntry(iterator);
    if (devices.hub>1) devices.hub=-1;
    return devices;
}
int AWMacHub(void) {return AWMacDevices().hub;}
// The AW39 USB 2 and SuperSpeed companion hubs are siblings. A storage
// interface can be downstream of either, including behind a second hub.
static bool underMonitor(Entry node) {
    Entry current=node;
    for (int i=0;i<24;i++) {
        Entry parent=0;
        Status status=api.parent(current,"IOService",&parent);
        if (i) api.releaseEntry(current);
        if (status || !parent) return false;
        current=parent;
        if (usbNumber(current,"idVendor")==0x0bda) {
            int product=usbNumber(current,"idProduct");
            if (product==0x5409 || product==0x0409) {
                api.releaseEntry(current);
                return true;
            }
        }
    }
    api.releaseEntry(current);
    return false;
}
int AWMacStorage(void) {
    initAPI();
    if (!api.numberID || !api.numberValue) return -1;
    // USB class 8 covers mass storage, including composite devices. Also
    // inspect block-storage ancestry for bridges with a vendor-specific class.
    // Only consult the registry. Never open a disk or inspect its contents.
    const char *services[]={"IOUSBHostInterface","IOUSBHostDevice","IOBlockStorageDevice"};
    const char *classes[]={"bInterfaceClass","bDeviceClass",NULL};
    for (int i=0;i<3;i++) {
        Ref match=api.matching(services[i]);
        Entry iterator=0,node=0;
        if (!match || api.list(0,match,&iterator)!=0 || !iterator) return -1;
        bool found=false;
        while (!found && (node=api.next(iterator))) {
            found=(!classes[i] || usbNumber(node,classes[i])==8) && underMonitor(node);
            api.releaseEntry(node);
        }
        api.releaseEntry(iterator);
        if (found) return 1;
    }
    return 0;
}
static bool connectPanel(Sink *out) {
    initAPI();
    reason="This Mac does not expose Apple silicon display control. Use the monitor's USB Switch to return the hub.";
    if (!api.ready) return false;
    reason="No compatible external display detected. Connect the AW39 directly and wake it.";
    Entry iterator=0,node=0;
    Ref match=api.matching("DCPAVServiceProxy");
    if (!match || api.list(0,match,&iterator)!=0 || !iterator) return false;
    int targets=0;
    while ((node=api.next(iterator))) {
        Ref service=propertyEquals(node,"Location","External") ? api.create(NULL,node) : NULL;
        if (service) {
            reason="Cannot identify the AW3926QW. Try a direct cable or use the monitor's USB Switch.";
            uint8_t edid[128]={0};
            bool valid=api.receive(service,0x50,0,edid,sizeof(edid))==0 && AWPlausibleEDID(edid,sizeof(edid));
            if (valid && ++targets==1) {
                out->av=service;
                out->chip=0x37;
                Entry parent=0;
                if (!api.parent(node,"IOService",&parent) && parent) {
                    if (propertyEquals(parent,"EPICProviderClass","AppleDCPMCDP29XX")) out->chip=0xb7;
                    api.releaseEntry(parent);
                }
            } else api.release(service);
        }
        api.releaseEntry(node);
    }
    api.releaseEntry(iterator);
    if (targets==1) {
        reason="The AW39 did not answer DDC/CI. Check Others → DDC/CI or switch from Windows.";
        return true;
    }
    if (targets>1) reason="Multiple AW3926QW displays found. Connect only one to use monitor controls.";
    if (out->av) {api.release(out->av);out->av=NULL;}
    return false;
}
static bool request(Sink sink,uint8_t code,bool write,uint16_t *value) {
    uint8_t packet[6]={0};
    uint32_t count=(uint32_t)AWRequest(packet,code,write,*value);
    if (!count) return false;
    // The transport can acknowledge before the scaler accepts a command.
    // Retry GET only here. AWPanel verifies every SET against the monitor.
    for (int attempt=0;attempt<(write?1:3);attempt++) {
        delayUS(30000);
        if (api.send(sink.av,sink.chip,0x51,packet,count)!=0) continue;
        if (write) return true;
        delayUS(65000);
        uint8_t reply[12]={0};
        if (!api.receive(sink.av,sink.chip,0x51,reply,sizeof(reply)) && AWReply(reply,sizeof(reply),code,value)) return true;
    }
    return false;
}
static bool readPanel(void *unused,AWState *out) {
    (void)unused;
    Sink s={0};
    if (!connectPanel(&s)) return false;
    *out=(AWState){0};
    bool ok=request(s,AW_MODE,false,&out->mode) && request(s,AW_PRIMARY,false,&out->primary)
         && request(s,AW_EXTRA,false,&out->extra);
    api.release(s.av);
    return ok;
}
static int sendUSB(int was,int (*probe)(void),bool (*valid)(void *),void *context) {
    Sink s={0};
    if (!connectPanel(&s)) return 0;
    uint16_t mapping=0,action=AW_USB_TOGGLE;
    int result=0;
    if (request(s,AW_USB_SWITCH,false,&mapping)) {
        int storage=was==1 ? AWMacStorage() : 0;
        if (was<0 || !probe || storage<0) result=AW_SKIP_UNKNOWN;
        else if (storage>0) result=AW_SKIP_DRIVE;
        else if (probe()!=was || (valid && (was!=1 || !valid(context)))) result=AW_SKIP_CHANGED;
        else result=request(s,AW_USB_SWITCH,true,&action);
    }
    api.release(s.av);
    return result;
}
static bool setPanel(void *unused,uint8_t code,uint16_t value) {
    (void)unused;
    if ((code!=AW_PRIMARY && code!=AW_MODE && code!=AW_EXTRA && code!=AW_USB_SWITCH && code!=AW_VIDEO_SWAP) ||
        (code==AW_VIDEO_SWAP && value!=AW_SWAP_PAIR) ||
        (code==AW_USB_SWITCH && value!=AW_USB_TOGGLE) ||
        (code==AW_PRIMARY && !AWKnownPort(value)) || (code==AW_MODE && !AWCount(value))) return false;
    if (code==AW_USB_SWITCH) return sendUSB(AWMacHub(),AWMacHub,NULL,NULL)==1;
    Sink s={0};
    if (!connectPanel(&s)) return false;
    bool ok=request(s,code,true,&value);
    api.release(s.av);
    return ok;
}
static void waitPanel(unsigned ms) { delayUS(ms*1000); }
AWTransport AWMacTransport(void) { return (AWTransport){NULL,readPanel,setPanel,waitPanel,sendUSB}; }
