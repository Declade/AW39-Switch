# AW39 Switch

[**Download for Mac**](https://github.com/Declade/AW39-Switch/releases/latest/download/AW39-Switch-Mac.zip) · [Download for Windows](https://github.com/Declade/AW39-Switch/releases/latest/download/AW39-Switch.zip) · [All releases](https://github.com/Declade/AW39-Switch/releases)

Use a mouse and keyboard on both sides of an Alienware AW3926QW split. The monitor moves its USB hub between computers while the pictures stay in place. AW39 Switch also saves monitor layouts and provides a separate presentation window for Teams.

## Set up the work Mac

**Upgrading to 2.5.1** — Quit the old Mac copy before opening the new app. Upgrade both computers for quicker divider checks and local USB storage detection. The saved layout and Follow mouse preference stay on each computer.

1. On an Apple silicon Mac running macOS 14 or newer, download **AW39-Switch-Mac.zip** above. If you use the release page, expand **Assets** and select that file. The two source archives are for developers.
2. Unzip the file in Finder. Open **AW39 Switch.app** if your organization permits it. The app is ad hoc signed and has no Apple notarization. If your Mac blocks it, use the approved software review process.
3. Keep the existing split. In **Monitor**, select **Check display and USB**. Look for **Equal halves** and **USB-C**. The receivers will be missing from the Mac while Windows owns the hub.
4. **Disconnect any USB storage from the monitor first.** Turn on **Follow mouse** on the Mac and then below the preview on Windows. The setting is off on first launch. Leave both apps running. The Mac window can be minimized and Windows can run in the system tray.

| Left pane | Right pane |
| --- | --- |
| Work Mac via the 90 W USB-C port | Windows PC via DisplayPort and USB-B |

![AW39 Switch showing the work Mac on the left, Windows on the right, and the Follow mouse control below the panes](AW39-Switch/Preview.png)

## Move between computers

- From Windows, move left through the middle of the divider in one motion. Leave the pointer on that side while USB reconnects. If macOS asks about the known accessories, click **Allow** with the built-in trackpad.
- From the Mac, move right to return. The pointer lands near the middle of the receiving edge. Each computer checks its own pointer and the hub connection locally. No keystrokes or mouse movements are sent over the network.
- To reach a second Windows display on the left, cross in the top or bottom tenth of the edge. Dragging or holding a modifier also bypasses the handoff.
- For manual recovery, use **Switch USB** in the app or **PIP/PBP → USB Switch** on the monitor. **Video Swap** changes the picture.

The app starts checking the monitor as soon as the pointer crosses the edge. A short notice shows which computer is receiving the hub. These notices stay hidden while the app’s presentation tools are in use. The physical USB connection can still take several seconds. The live split test verified both receivers on the Mac and their return to Windows. The new gesture detection was tested in simulation.

**Drive on AW39** means the app detected storage on the monitor and skipped the handoff. Safely eject and disconnect the drive, then cross again. Keep drives connected directly to your computer. An app can only check devices visible on its own computer. Switching via the monitor controls or changing layouts can also disconnect devices.

## Layouts and Teams

Use **Three sources** for a large Windows pane on the left with USB-C above HDMI 2 on the right. For a Mac inset over Windows, mark the inset once using **Outline Mac picture**. For Teams, open **Teams sharing** on the computer running the meeting and share the **ShareFrame Audience** window.

[Mac setup and troubleshooting](AW39-Switch/README-Mac.md) · [Windows setup and troubleshooting](AW39-Switch/README.md) · [Third-party notices](AW39-Switch/mac/THIRD-PARTY.txt)

## Build from source

A normal installation uses the release download. To build the combined app from the repository root, use one of the following commands.

**macOS 14 or newer with Apple Command Line Tools**

~~~sh
bash AW39-Switch/mac/build-mac.command
~~~

This runs local tests, builds and ad hoc signs the native app, runs the sample smoke test and reveals the output in Finder.

**Windows 11 with .NET Framework 4.8 and the Windows 10 or 11 SDK**

~~~powershell
.\AW39-Switch\build.ps1 -Test -Package -OutputFolder .\AW39-Switch\.build\release
~~~

The tests use a simulated monitor. Release downloads include the app and source. [SHA-256 checksums](https://github.com/Declade/AW39-Switch/releases/latest/download/SHA256SUMS.txt) are available for both ZIPs.
