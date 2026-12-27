#pragma once
#include <stdbool.h>
#include <stdint.h>
#include <stddef.h>

enum { AW_DP=0x0f, AW_H1=0x11, AW_H2=0x12, AW_USB=0x1b };
enum { AW_FULL=0, AW_INSET=0x21, AW_LARGE=0x22, AW_EQUAL=0x24, AW_WIDER=0x29, AW_WIDEL=0x2a,
       AW_STACKR=0x31, AW_STACKL=0x32, AW_COLUMNS=0x34 };
enum { AW_PRIMARY=0x60, AW_VIDEO_SWAP=0xe5, AW_USB_SWITCH=0xe7, AW_EXTRA=0xe8, AW_MODE=0xe9 };
enum { AW_SWAP_PAIR=0xf010 };
enum { AW_USB_TOGGLE=0xff00 };
enum { AW_SKIP_CHANGED=-1, AW_SKIP_DRIVE=-2, AW_SKIP_UNKNOWN=-3 };

typedef struct { uint8_t mode, input[3]; } AWProfile;
typedef struct { uint16_t mode, primary, extra; } AWState;
typedef struct {
    void *context;
    bool (*read)(void *context,AWState *out);
    bool (*set)(void *context,uint8_t feature,uint16_t value);
    void (*wait)(unsigned ms);
    // One E7 action. Recheck the local sender after the last hardware read.
    // AW_SKIP_* results never transmit a command or start a retry.
    int (*guardedUSB)(int was,int (*probe)(void),bool (*valid)(void *),void *context);
} AWTransport;

typedef enum {
    AW_OK, AW_UNAVAILABLE, AW_INVALID, AW_NOHOST, AW_RECOVERED, AW_FAILED, AW_CHANGED
} AWResult;

typedef struct {
    AWResult result;
    AWState before, after;
    bool changed;
} AWChange;

typedef enum {
    AW_USB_OFFLINE, AW_USB_NEEDS_SPLIT, AW_USB_WRONG_HOST, AW_USB_REJECTED,
    AW_USB_PICTURE_UNKNOWN, AW_USB_PICTURE_CHANGED, AW_USB_UNVERIFIED, AW_USB_RELEASED, AW_USB_RECEIVED, AW_USB_CANCELLED,
    AW_USB_STORAGE, AW_USB_UNCHECKED
} AWUSBResult;

// Probe is local USB presence (1 present, 0 absent, -1 unknown).
typedef struct { int hub,keyboard,mouse; } AWUSBDevices;
AWUSBDevices AWMacDevices(void);
int AWMacHub(void);
int AWMacStorage(void);
bool AWUSBReady(AWState state);
AWUSBResult AWUSBHandoff(AWTransport io, int (*probe)(void), AWState *out);
AWUSBResult AWUSBAtEdge(AWTransport io,int (*probe)(void),AWState *out,const AWState *expected,
    bool (*atEdge)(void *),void *context);

int AWCount(int mode);
bool AWKnownPort(int code);
uint8_t AWInput(AWState state,int window);
uint8_t AWHome(AWState state);
bool AWValid(AWProfile profile);
AWProfile AWDefault(int index);
void AWAssign(AWProfile *profile,int window,uint8_t input);
uint32_t AWEncode(AWProfile profile);
AWProfile AWDecode(uint32_t stored, int index);
bool AWMatches(AWState a,AWState b);
bool AWRead(AWTransport io,AWState *out);
AWChange AWApply(AWTransport io,AWProfile profile,bool full);
AWChange AWUndo(AWTransport io,AWChange previous);
AWTransport AWMacTransport(void);
const char *AWConnectionHint(void);
bool AWPlausibleEDID(const uint8_t *block, size_t size);
bool AWReply(const uint8_t *bytes,size_t size,uint8_t feature,uint16_t *value);
size_t AWRequest(uint8_t *bytes,uint8_t code,bool write,uint16_t value);
