"""Package the Mac app and the files required for an offline native rebuild."""
from pathlib import Path
import stat
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
from verify import verify_zip, check

code = Path(__file__).resolve().parent
aw = code.parent
root = aw.parent
app = aw/".build/mac/AW39 Switch.app"
archive = aw/"AW39-Switch-Mac.zip"
files = {}
for path in sorted(app.rglob("*")):
    if path.is_file():
        files[path.relative_to(app.parent).as_posix()]=path
files["Getting started.md"]=aw/"README-Mac.md"
files["THIRD-PARTY.txt"]=code/"THIRD-PARTY.txt"
files["Source/build-mac.command"]=code/"build-mac.command"
for path in [root/"Tests/FrameTests.c",root/"Resources/Desktop.png",code/"AW39.icns",code/"Info.plist"]:
    files["Source/"+path.relative_to(root).as_posix()]=path
for folder in [root/"src",code]:
    for path in sorted(folder.iterdir()):
        if path.suffix in [".h",".c",".m"] and path.name!="main.m":
            files["Source/"+path.relative_to(root).as_posix()]=path

def contents(file):
    data=file.read_bytes()
    if file.name.endswith(".command"):
        data=data.replace(b"\r\n",b"\n")
        check(data.startswith(b"#!/bin/bash\n"),"shell interpreter")
    return data

with ZipFile(archive,"w",compression=ZIP_DEFLATED,compresslevel=9) as z:
    for label,path in files.items():
        check(path.is_file() and not path.is_symlink(),label)
        f=ZipInfo.from_file(path, label)
        f.create_system=3
        f.external_attr=(stat.S_IFREG | (0o755 if label.endswith(("/AW39Switch",".command")) else 0o644))<<16
        z.writestr(f,contents(path),compress_type=ZIP_DEFLATED,compresslevel=9)
verify_zip(archive)
with ZipFile(archive) as z:
    check(len(z.infolist())==len(files),"archive length")
    for item in z.infolist():
        check(z.read(item)==contents(files[item.filename]),"stored file contents")
    check(z.getinfo("Source/build-mac.command").external_attr >> 16 & 0o111==0o111,"build script permissions")
    for path in ("src/Capture.m","src/Views.m","src/Frame.c","src/Platform.h","AW39-Switch/mac/ShareMain.m",
                 "AW39-Switch/mac/AWMonitor.m","AW39-Switch/mac/AWDevice.c","AW39-Switch/mac/AWPanel.c",
                 "AW39-Switch/mac/AWPointer.h","AW39-Switch/mac/AWPanel.h","AW39-Switch/mac/AWMonitor.h",
                 "AW39-Switch/mac/AWPanelTests.c","AW39-Switch/mac/AWDeviceTests.c","Tests/FrameTests.c",
                 "AW39-Switch/mac/AW39.icns","Resources/Desktop.png"):
        check("Source/"+path in z.namelist(),"native rebuild file "+path)
print(f"Verified {len(files)} files in {archive}")
