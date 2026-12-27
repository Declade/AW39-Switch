"""Check both Darwin binaries and the ad hoc resource seal without requiring macOS.
This is a package-integrity check. Use codesign --verify on a Mac for OS verification.
"""
from pathlib import Path
import hashlib, plistlib, struct
from zipfile import ZipFile

def check(ok, description):
    if not ok:
        raise ValueError(description)

def digest(data):
    return hashlib.sha256(data).digest()

def verify_signature(data, offset, length, info, resources):
    check(offset+length==len(data), "signature is the last load data")
    sig = data[offset:offset+length]
    magic, size, count = struct.unpack_from(">III",sig)
    check(magic==0xfade0cc0 and size<=length, "signature container")
    slots = {}
    for i in range(count):
        slot, pos=struct.unpack_from(">II",sig,12+i*8)
        entrylen=struct.unpack_from(">I",sig,pos+4)[0]
        check(slot not in slots and entrylen>=8 and pos+entrylen<=size, "invalid embedded signature slot")
        slots[slot]=sig[pos:pos+entrylen]
    # rcodesign verify 0.29 tries to parse this empty CMS payload as if a
    # signing certificate were present. Ad hoc signatures have no CMS data.
    # https://developer.apple.com/documentation/security/kseccodeinfocms
    check(set(slots)=={0,2,65536} and slots[65536]==struct.pack(">II",0xfade0b01,8), "ad hoc CMS field")
    cd = slots[0]
    magic, _, version, flags, hashes, ident, nspecial, ncode, limit, hlen, algo, _, pageshift=struct.unpack_from(">9I4B",cd)
    check(magic==0xfade0c02 and flags&2 and version>=0x20400,"expected an ad hoc CodeDirectory")
    check(cd[ident:].split(b'\0')[0]==b'local.aw39switch.mac', "bundle ID")
    check(hlen==32 and algo==2 and limit==offset and nspecial==3,"signature settings")
    page=1<<pageshift
    check(ncode==(limit+page-1)//page, "page count")
    for slot,raw in enumerate([info,slots[2],resources],1):
        p=hashes-slot*hlen
        check(digest(raw)==cd[p:p+hlen],f"special slot {slot} mismatch")
    for i in range(ncode):
        p=hashes+i*hlen
        check(digest(data[i*page:min(limit,(i+1)*page)])==cd[p:p+hlen], f"code page {i} mismatch")
    return ncode

def verify(get):
    info=get('Info.plist')
    meta=plistlib.loads(info)
    check(meta['CFBundleIdentifier']=='local.aw39switch.mac' and meta['LSMinimumSystemVersion']=='14.0','app metadata')
    check(meta['CFBundleShortVersionString']=='2.5.1' and meta['CFBundleVersion']=='8','release version')
    check(meta['CFBundleExecutable']=='AW39Switch' and meta['CFBundleName']=='AW39 Switch','binary name')
    resources=get('_CodeSignature/CodeResources')
    records=plistlib.loads(resources)['files2']
    check(set(records)=={'Resources/AW39.icns','Resources/Desktop.png'},'resource list')
    for name,value in records.items():
        check(digest(get(name))==value["hash2"],"resource mismatch "+name)
    check(struct.unpack_from(">II",get("Resources/Desktop.png"),16)==(3440,1440),"demo size")
    icon=get("Resources/"+meta["CFBundleIconFile"])
    check(struct.unpack_from(">4sI",icon)==(b'icns',len(icon)),"icon container")
    pos=8
    for pixels in [16,32,64,128,256,512,1024,32,64,256,512]:
        length=struct.unpack_from(">I",icon,pos+4)[0]
        check(icon[pos+8:pos+16]==b'\x89PNG\r\n\x1a\n',"icon frame")
        check(struct.unpack_from(">II",icon,pos+24)==(pixels,pixels),"icon resolution")
        pos+=length
    check(pos==len(icon),"icon length")
    fat = get('MacOS/'+meta['CFBundleExecutable'])
    check(struct.unpack_from(">II",fat)==(0xcafebabe,2),"universal Mach-O")
    cpus={0x100000c:'arm64',0x1000007:'x86_64'}
    for idx in range(2):
        cpu,sub,off,sz,align=struct.unpack_from(">IIIII",fat,8+20*idx)
        arch=cpus.pop(cpu)
        check(off%(1<<align)==0 and off+sz<=len(fat),"architecture alignment")
        data=fat[off:off+sz]
        magic,abi,_,kind,ncmds,sizeofcmds,flags,_=struct.unpack_from("<8I",data)
        check(magic==0xfeedfacf and abi==cpu and kind==2 and flags&0x200000,"PIE executable")
        pos=32
        checks=set()
        libs=set()
        for _ in range(ncmds):
            cmd,size=struct.unpack_from("<II",data,pos)
            if cmd==0x1d:
                n=verify_signature(data,*struct.unpack_from("<II",data,pos+8),info,resources)
                checks.add('signature')
            elif cmd==0x32:
                check(struct.unpack_from("<II",data,pos+8)==(1,14<<16),"macOS minimum version")
                checks.add('os')
            elif cmd==0x80000028:
                checks.add('main')
            elif cmd==0xc:
                namepos=struct.unpack_from("<I",data,pos+8)[0]
                lib=data[pos+namepos:pos+size].split(b'\0')[0].decode()
                check(lib.startswith(('/System/Library/Frameworks/','/usr/lib/')), "unexpected library "+lib)
                libs.add(lib.split('/')[-1])
            pos+=size
        check(pos==32+sizeofcmds and len(checks)==3,"missing load commands")
        check({'AppKit','ScreenCaptureKit','CoreGraphics','VideoToolbox','Carbon'}<=libs,"required frameworks")
        check(b'\0enabled\0' not in data and b'\0isEnabled\0' in data, 'Cocoa getter')
        check(b'\0hidden\0' not in data and b'\0isHidden\0' in data, 'Cocoa visibility')
        check(all(s in data for s in (b'AWMonitor',b'ShareFrame Audience',b'AW39.layout.',b'pauseForMonitor')), 'combined application')
        check(all(s in data for s in (b'switchUSB:',b'toggleFollow:',b'CGWarpMouseCursorPosition',b'--usb-status')), 'USB menu and mouse handoff')
        check(all(s in data for s in (b'showNotice:warning:',b'beginActivityWithOptions:reason:',b'endActivity:')), 'USB feedback and background activity')
        if arch=='arm64':
            check(all(s in data for s in (b'IOUSBHostInterface',b'bInterfaceClass',b'IOBlockStorageDevice')), 'storage check')
            check(all(s in data for s in (b'IOUSBHostDevice',b'idVendor',b'idProduct',b'CFNumberGetValue')), 'USB presence check')
            check(all(s in data for s in (b'IOAVServiceReadI2C',b'IOAVServiceWriteI2C',b'DCPAVServiceProxy')), 'DDC transport')
        print(f"PASS {arch}, minimum macOS 14, {len(libs)} system libraries, {n} code pages and 3 sealed slots")

def verify_zip(zip_path):
    with ZipFile(zip_path) as z:
        prefix="AW39 Switch.app/Contents/"
        check(z.testzip() is None,"archive CRC")
        check(z.getinfo(prefix+'MacOS/AW39Switch').external_attr >> 16 & 0o111==0o111,"executable permission")
        verify(lambda name:z.read(prefix+name))

if __name__=="__main__":
    verify(lambda name:(Path(__file__).resolve().parents[1]/".build/mac/AW39 Switch.app/Contents"/name).read_bytes())
