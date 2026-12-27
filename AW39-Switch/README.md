# AW39 Switch 2.5.1 for Windows

Open **AW39 Switch.exe** on your Windows PC. **Monitor** switches the Alienware AW3926QW between physical inputs. **Teams sharing** frames a local app window or screen region for a meeting. The app opens without starting capture or changing the display. Alienware Command Center is optional.

**Hide in system tray** keeps the shortcuts active. Left-click the three-colour tray icon to reopen the editor or right-click it for the monitor and sharing controls. Closing the editor or choosing **Quit** stops capture and releases the shortcuts. A confirmed monitor layout remains active.

On Apple silicon, use **AW39-Switch-Mac.zip** on the Mac. Each computer captures its own windows. The monitor combines their video signals for you to see. It does not expose a combined picture to either computer.

## Switch the mouse and keyboard

For the current split, the work Mac is on the left and Windows is on the right. **Follow mouse** moves both receivers when you cross the divider. Each computer checks its own pointer and the monitor’s USB connection. No keyboard shortcut, network connection or screen recording is needed. Leave both copies of AW39 Switch running. The setting is off on first use and saved separately on each computer.

| Connection | AW39 socket |
| --- | --- |
| Windows PC | DisplayPort **5** for video and the square USB-B **7** for data |
| Work Mac | Direct USB-C **6**, marked 90 W, using a cable that carries video and data |
| Private Mac | Dock to HDMI 2, using its own keyboard and trackpad |
| Keyboard and mouse receivers | One USB-A **9** in the cable bay near USB-B and another USB-A **10** on the underside by the headphone jack |

The USB-C socket by the headphones is downstream and does not take a video signal. [Dell’s port diagram, pages 10–11](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=10)

1. **Eject and disconnect USB drives before enabling Follow mouse.** The whole hub moves, including connected cameras or audio devices. Click the **ⓘ** beside **Switch USB** to check where Windows finds the Logitech G915 and Razer Basilisk receivers.
2. Keep **Others → DDC/CI** on. Check **USB → DP Assign To → USB-B** in the monitor menu. Open and unlock the MacBook. When macOS asks about the known monitor or receivers, use the built-in trackpad to choose **Allow**. Leave work security settings in place. [Apple’s accessory approval guide](https://support.apple.com/en-us/102282)
3. Use the existing split. On the Mac, open **Monitor → Check display and USB**. The Mac should recognize the AW39 over USB-C and show the split. Missing USB devices are expected while Windows has them. Enable **Follow mouse** on the Mac first, then under the preview on Windows. The menu bar and tray menu also have this option. You can minimize the Mac window and hide Windows in the tray.
4. Move left through the middle of the divider in one motion. Leave the pointer on the other side while the receivers reconnect. Move right from inside the Mac pane to come back. The pointer arrives near the middle of the edge. The two apps never transmit pointer coordinates or keystrokes to each other. Only one computer has the receivers at a time.
5. To reach the ASUS, cross near the top or bottom tenth of the Windows edge. Moving across while dragging or holding a modifier also skips the transfer. If needed, use **Switch USB** in the app or the monitor joystick and **PIP/PBP → USB Switch**. **Video Swap** changes the picture. [Dell’s USB Switch instructions, pages 57–58](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=57)

**Storage.** Keep drives connected directly to a computer. Before Windows releases the hub, the app checks both USB 2 and SuperSpeed ports for storage. If you see **Drive on AW39**, safely eject and disconnect the drive, move back into your pane and cross again. Follow mouse stays enabled. No request is queued. A local check cannot protect storage attached to the other computer, detect every adapter or prevent switching through the joystick or a layout change. [Safely remove hardware in Windows](https://support.microsoft.com/en-us/windows/hardware/safely-remove-hardware-in-windows)

**Timing and feedback.** The app starts the live monitor check on crossing. Continuing onto a neighboring display no longer cancels the gesture just because the pointer traveled far. Move back before the USB request to cancel. A short notice indicates the outgoing request and the incoming hub. Notices are suppressed while ShareFrame is using a live source or audience window. USB reconnection still takes time. Keep both receivers in the monitor, and make sure a dual-mode mouse is using its USB receiver.

**Other layouts.** Follow mouse uses the shared segment of adjacent DisplayPort and USB-C panes. It stays idle in full screen or if a third pane separates the two. For a small or large Mac picture over Windows, click **Outline Mac picture** on Windows once and trace the actual inset. Repeat after changing its size, corner or screen resolution. Move into the outlined picture to switch to the Mac. Cross the middle of any inset edge to return. An inset with Windows as the small picture is unsupported. If the layout changed outside the app, refresh both computers.

Each handoff sends one USB action. The app checks local hub ownership for up to ten seconds and rereads the active video panes. A local disconnect alone cannot confirm that the other computer accepted the receivers. The app sends no automatic retry or video command. If the result is uncertain, it stops following on the sending side. Check the devices and enable the setting again once the problem is resolved. The USB action was verified on the AW39 with the Mac on the left and Windows on the right. [Background on Dell USB switching](https://github.com/tatimblin/delldisplay/blob/main/docs/kvm.md)

## Switch the monitor

**Ctrl + Alt + 9** or **Three sources** toggles the original split. Windows fills the left half on DisplayPort. USB-C occupies the upper right, with HDMI 2 below it. **Ctrl + Alt + 0** returns to full-screen Windows.

Presets 1–4 are editable. Saved preferences override the defaults below. The dedicated 9 shortcut always keeps the original three-way arrangement.

| Keys | Starting layout |
| --- | --- |
| Ctrl + Alt + 1 | Windows on DisplayPort fills the left half. USB-C is above HDMI 2 on the right. |
| Ctrl + Alt + 2 | Windows on DisplayPort fills the left half. USB-C is above HDMI 1 on the right. |
| Ctrl + Alt + 3 | DisplayPort, USB-C and HDMI 2 in three columns |
| Ctrl + Alt + 4 | USB-C inset over DisplayPort |
| Ctrl + Alt + 0 | Full screen on the Windows connection, normally DisplayPort |

Press the same shortcut again to go back to full screen. Allow time for Windows to reconnect when the resolution changes. A full-screen request during a change is queued while the connection recovers. If the connection times out, the app discards the queued command. Use the number row above the letters. If a shortcut is already taken, the buttons and the tray menu still work. You can turn off global shortcuts at the bottom left of the Monitor tab.

## If a switch leaves a black screen

1. If both Windows displays freeze, wait for the desktop to return before switching again. If it stays black, press **Windows + Ctrl + Shift + B** once on a keyboard connected to the PC. You may hear a beep or see the displays flicker. [Microsoft’s blank screen guidance](https://support.microsoft.com/en-us/windows/hardware/display-graphics/troubleshooting-blank-screens-in-windows)
2. To keep Windows in place, use two presets with the same layout and DisplayPort in the same main pane. Change only the other inputs. Moving directly between these presets avoids changing the layout or the main input. Pressing the shortcut for the already active view returns to full screen.
3. If you only need to move the keyboard and mouse, the monitor offers **PIP/PBP → USB Switch** in a split. The physical USB upstream connections and assignments must be in place. **Video Swap** is a separate command for a two-window PBP layout. [Dell’s AW3926QW guide, pages 57–58](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=57)

The app waits for a steady Windows display path after a change. It rechecks the AW39 identity before another command. The stability check allows up to 24 seconds for a reconnect. A slow Windows call can take longer. If the path stays unavailable or a new connection replaces one that was just read, the app stops sending changes, including automatic undo. Once Windows is back, use **Refresh** to read the current layout. A confirmed split can remain active. This protection applies to commands sent from the Windows app. It cannot intercept the monitor’s joystick or prevent a Windows graphics crash.

## Display check

Choose **Display check** in the sidebar or tray. The standalone `--display-check` option also works while an older copy of AW39 Switch is running. It reads Windows display data without sending monitor commands or taking over shortcuts. The display check shows active signal modes, recent AW39 disconnects and graphics errors. The weekly count uses Windows system crash code 0x116 and NVIDIA event 153 records marked as completed TDR resets. Some drivers log different messages. A zero count does not guarantee a healthy GPU.

**Watch for 2 minutes** samples Windows display paths about every 400 ms and records changes in memory. Stop it early with **Stop watching**. **Refresh** reads the latest Windows events. **Copy report** copies the device models, video modes and event times to the clipboard. The app does not record screen images, audio, keystrokes or device serial numbers during this check. Closing the check discards the samples. No service is installed.

Windows retains the most recent arrival time for each display identity. This can leave older removal events without a matching return time. A gap can include time intentionally spent on another source. If a query stalls, the watch labels the delay as a sampling pause. A Windows signal can also remain active while the physical screen is black. These observations help isolate the issue without establishing a specific hardware or driver fault.

## Set up a split

1. Select the preset you want to edit. Choose **Stack right**, **Three columns**, **Stack left**, or the two-input menu. The menu includes two side-by-side sizes with unequal widths, an equal split and two inset sizes. The monitor provides fixed shapes.
2. Click a pane to choose a physical port. Drag one pane onto another to exchange them. Keep this Windows PC in the layout. Choose **Name inputs** to label a device once you know which cable it uses. The pencil renames a preset.
3. **Save preset** stores the draft without changing the display. **Try layout** applies a new arrangement. Choose **Keep and save** within 20 seconds after the monitor responds, or the app will try to restore the previous view. Escape cancels the trial. A previously confirmed preset applies directly. Shortcuts always use the saved version.
4. To reuse an arrangement you set on the monitor or in Alienware Command Center, refresh and choose **Copy active split**, then save the preset.

## Present a region in Teams

1. On the computer running the meeting, open **Teams sharing**. **Open demo window** uses the included sample and needs no screen capture. Close the demo before setting up a real presentation.
2. Select **Choose source**. Use the Windows picker to choose one application window for isolation, or a display for a region across applications. A display can include notifications or anything else that enters the selected area.
3. Use a frame size or **Fit all**. Drag the selection to move it. Resize a corner or click the preview in Fit all to start a region. Arrow keys nudge the frame. Hold Shift to move farther. Escape cancels a drag. A live drag changes the output when you release. Click a numbered view slot to remember a frame for the current source, or Alt-click it to replace a view.
4. Check **Audience preview**, then select **Open audience window**. In the Teams meeting choose **Share → Window → ShareFrame Audience**. Check the Teams preview. Share only that window. The editor shows the full source for your own use. Leave the audience window open and unminimized. [Microsoft’s window sharing guide](https://support.microsoft.com/en-us/teams/meetings/present-content-in-microsoft-teams-meetings)
5. Press **Ctrl + Alt + B** to hide or show the audience image. While hidden you can reframe before showing the new selection. **Ctrl + Alt + F** moves a display region to the pointer. The shortcuts appear when available. The optional **Show border** switch marks the display region when Windows supports it. The editor also shows the selected region.
6. End sharing in Teams and click **Stop** here. Hiding the audience leaves local preview running. Closing just the audience window also leaves the editor active. A monitor switch stops a real capture. After a screen change, choose your source again. A resize hides the output and clears saved views so you can check the new framing.

AW39 Switch uses Windows Graphics Capture locally. It has no Teams account access, network service, audio capture or file recorder. It does not start a meeting or choose what Teams transmits. Protected or off-screen windows can appear blank. Keep the chosen app visible if this happens. For a display region, the app places the output on another screen or in unused space when possible. Windows versions that support per-session exclusion can omit this output from the local capture while Teams can still select it. If space is limited, use a smaller region or choose a single app window.

## What to expect

- Monitor control uses DDC/CI independently of the sharing tools. It needs no screen permission, admin rights or startup entry. Preferences are stored in `%LOCALAPPDATA%\AW39 Switch\layouts.json`.
- Both right-stack combinations were tested on this AW3926QW. Windows switched between 5120 × 2160 and 2560 × 2160. Earlier settings may still label HDMI 2 as the work Mac. Update **Name inputs** after changing the wiring. Windows cannot identify the computer on another input or verify its picture. The remaining shapes were tested in simulation. The program checks the monitor's advertised modes before writing.
- The display can go blank briefly when changing video layouts. PIP/PBP disables Smart HDR and is incompatible with active Esports Mode and Other Modes. Changing the main source can also affect which PC controls peripherals connected through the monitor. Only **Switch USB** sends the USB action. The app sends no power, brightness or HDR commands.
- An empty pane can mean the device is asleep or the wrong input is selected. USB-C needs a video-capable cable and source. If anything looks wrong, use **Ctrl + Alt + 0**. If the Windows link is lost, use the monitor's joystick to select DisplayPort and set PIP/PBP Mode to Off. Turning the split off may leave the last secondary port choices in monitor memory.
- If the monitor is missing, wake it, close its on-screen menu, check **Others → DDC/CI → On** and refresh. The app requires one active AW3926QW on an unambiguous Windows display path. It checks the display name and the DDC capabilities before writing.
- Dell also provides these controls under **Alienware Command Center → Dashboard → AW3926QW → Setting → Input**. The app's inset illustration is approximate. Use **Change PIP Position** in Command Center for corner switching.

## Command line

Use these arguments with a Windows shortcut, a macro pad or a terminal. The app runs as a single instance. The two status commands are read-only. Running **--usb** performs one USB handoff when the split is compatible. It uses the running app and returns before the handoff is verified.

```powershell
& '.\AW39 Switch.exe' --tray
& '.\AW39 Switch.exe' --share
& '.\AW39 Switch.exe' --stack
& '.\AW39 Switch.exe' --toggle 1
& '.\AW39 Switch.exe' --full
& '.\AW39 Switch.exe' --status | Out-String
& '.\AW39 Switch.exe' --usb-status | Out-String
& '.\AW39 Switch.exe' --display-check
& '.\AW39 Switch.exe' --link | Out-String
```

## Source and verification

The portable Windows executable targets Windows 11 with .NET Framework 4.8. To rebuild, install the Windows 10 or 11 SDK with Windows.winmd and use the .NET Framework 4.8 compiler. Run `.\build.ps1 -Test -Package` in the extracted folder. Close any running copy before rebuilding in place, or supply `-OutputFolder`. The tests use an emulated display and include a real 20-second undo countdown. Add `-CheckTray` to exercise temporary hotkey registration and the hidden desktop window, also using an emulated display.

The optional `-CheckCapture` test briefly shows a tiny colour pattern and sample audience output. A second capture checks that the audience receives the crop and privacy screen. It tests the monitor exclusion API using an unstarted display session. No desktop frames are read. The tests do not join a meeting or switch hardware.

The layout diagrams and Command Center controls are in the [AW3926QW user guide, pages 55–57 and 78–79](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=56). The control codes are vendor-specific. The implementation uses [Windows monitor configuration functions](https://learn.microsoft.com/en-us/windows/win32/api/lowlevelmonitorconfigurationapi/nf-lowlevelmonitorconfigurationapi-getvcpfeatureandvcpfeaturereply) and the [Dell layout and input field observations](https://github.com/tatimblin/delldisplay/blob/main/docs/pxp.md) and [two-way split values](https://github.com/SPDG/dell-monitor-tool/blob/master/model.go) from other Dell panels. This is an independent, locally built, unsigned utility.
