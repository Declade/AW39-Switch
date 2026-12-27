# AW39 Switch 2.5.1 for Mac

**Updating** — Quit the old AW39 Switch app. Unzip the new Mac release, replace the previous app and open the new copy. The same preferences are reused. Confirm **Follow mouse** is on. Keep the current picture in place.

Run this copy on the Mac when you present from Teams on the Mac. It combines monitor presets and the ShareFrame controls in two tabs. The app starts with a local sample. It does not record a movie, capture audio, send anything to a meeting, or transfer pictures between computers.

## First use

1. Unzip **AW39-Switch-Mac.zip** on a Mac running macOS 14 or newer. Keep the **AW39 Switch.app** bundle intact. Quit the old standalone ShareFrame first to avoid duplicate shortcuts or audience windows.
2. Open **AW39 Switch** if allowed on your work Mac. The included build is ad hoc signed for local use and has no Apple notarization. If your organization blocks it, use its approved review process. The archive includes the native source and build script.
3. On **Monitor**, check the connection. For monitor switching you need Apple silicon, one AW3926QW and a video connection that carries DDC/CI. A dock or HDMI adapter may pass a picture but block control commands. Keep **Others → DDC/CI** on. If the connection check fails, Windows **Ctrl + Alt + 9** can still set the split. The Mac can present its own content independently.
4. To explore the sharing tools before a meeting, switch to **Teams sharing** and choose **Open demo window**. This only displays the supplied sample. Close it before presenting your own content.

## Switch the mouse and keyboard

Use the **90 W USB-C** port on the AW39 for a direct video and data connection to the work Mac. Keep the PC on DisplayPort and USB-B. Plug the receivers into the monitor’s two USB-A sockets, one near the square USB-B connector and one next to the headphone jack. Ports **6**, **7**, **9** and **10** are marked on [Dell’s wiring diagram](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=10).

In the monitor menu check **USB → DP Assign To → USB-B**. Use an existing split with DisplayPort and USB-C visible. HDMI 2 can keep showing the private Mac. **Eject drives on the AW39 first.** The whole USB hub moves.

Open the MacBook lid and unlock it with its own keyboard. If macOS asks whether to connect the known hub or receivers, click **Allow** using the built-in trackpad. If access was denied, macOS can ask again on the next connection. Leave your work security settings in place. [Apple’s accessory approval guide](https://support.apple.com/en-us/102282)

Select **Check display and USB**. The first line tells you whether macOS currently sees the AW39 hub, the Logitech G915 receiver and the Razer Basilisk receiver. This is read-only. While Windows has control, missing receivers on the Mac are expected. If USB has been handed to the Mac and all are missing, check approval and the direct cable first. If only one receiver is missing, reseat just that receiver. The status shows USB detection and cannot confirm the radio pairing or the movement of the pointer.

With the Mac on the left and Windows on the right, leave both pictures as they are. Check that the Mac app shows **Equal halves** and USB-C, then enable **Follow mouse** below **Check display and USB**. Enable **Follow mouse** under the Windows preview next. Keep both apps running. You can minimize the Mac controls. The preference is saved locally and starts off on each computer.

Move left from inside the Windows pane through the middle of the divider. Wait for the receivers to reconnect. Use the Mac’s own trackpad to approve known accessories if asked. To return to Windows, move right from inside the Mac pane. The app ignores drags, held modifiers and the outer tenth at each end of the edge. For a small Mac inset over Windows, mark the inset on Windows first and return via the middle of any inset edge.

The app starts checking the monitor on crossing. A quick move onto the laptop display can still trigger the transfer. Reversing into the Mac pane before the USB request cancels it. A short notice shows the requested destination or the arrival of the hub. The app suppresses these notices during ShareFrame capture and presentation.

**Drive on AW39** means the Mac detected storage on a monitor hub and skipped the handoff. Eject the drive in Finder, disconnect it from the monitor, then move back inside your pane and cross again. Follow mouse stays enabled. No request is queued. Keep drives plugged directly into a computer. The local check cannot see devices on Windows, detect every adapter or prevent the monitor controls and layout changes from moving the hub.

The two apps check their own local pointers and USB devices. No keystrokes or pointer coordinates travel over the network. The pointer lands near the middle of the receiving edge. A short pause is normal while the hub reconnects. Full screen and unrelated layouts leave the feature idle. Use the Mac trackpad and **Switch USB** in the menu bar for a manual transfer. If the Mac cannot reach the AW39 over DDC/CI, use the joystick and **PIP/PBP → USB Switch** in the split. [Dell’s KVM instructions](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=57)

In a live test with the two panes active, Windows could send the AW39 hub to the Mac and bring it back. Both receivers worked on the Mac. The next check is whether this Mac can control the AW39 over USB-C to send them back itself. The app allows up to ten seconds for the hub to reconnect. It never repeats the toggle automatically. [Background on Dell USB switching](https://github.com/tatimblin/delldisplay/blob/main/docs/kvm.md)

## Your first preset

| Left half | Right half |
| --- | --- |
| Work Mac on USB-C | Windows PC on DisplayPort |

Existing presets take priority. If the current layout already matches, pressing the layout button will return the Mac to full screen. For three sources, press **Control + Option + Command + 9** or choose **Three sources**. This puts Windows on the left and the work Mac above HDMI 2 on the right. Choose **Keep layout** or **Keep and save** within 20 seconds after a trial starts. If you do nothing, the app requests the previous arrangement. This requires a working connection. An intervening change from another controller is left in place.

Press the same preset again to give the **Mac** the full screen, or use **Control + Option + Command + 0**. For full-screen **Windows**, use **Ctrl + Alt + 0** on the PC. Switching can briefly blank the screen and turn off Smart HDR. If software control is lost, use the joystick to select the desired input and set the PIP/PBP mode to Off.

Select a preset and use the layout and port menus to rearrange it. Selecting a port already in a pane swaps the two. Keep this Mac connected to a visible pane. The panel offers fixed divisions. **Save preset** stores the change on this Mac without switching. **Copy active split** copies what the last connection check found. **Check display and USB** refreshes the state after switching from the PC.

The other starting presets use Windows left and Mac right, three columns, and a Mac inset over Windows. Include USB-C in any preset you plan to use from the work Mac. Monitor settings are stored locally under `local.aw39switch.mac`. The two computers can have different secondary presets. Closing the controls quits the app.

## Present in Teams

1. Choose **Teams sharing → Choose source**. Select a single app window for isolation, or choose a display to frame an area across apps. A display frame can include alerts, other applications and anything that moves into that area.
2. If prompted, allow screen recording for **AW39 Switch** and **Microsoft Teams** in **System Settings → Privacy & Security → Screen & System Audio Recording**. Some macOS versions call this **Screen Recording**. Relaunch the app if requested. Teams in a browser also needs permission for that browser. Follow your workplace policies.
3. Pick a frame size or **Fit all**. Drag the selection to move it, resize a corner, or use the arrow keys. Click an empty view slot to save the current framing for this source. Option-click to replace it. The optional border marks a display region. Check the preview.
4. Choose **Open audience window**. In the Teams meeting, use **Share → Window** and select **ShareFrame Audience** only. Keep the audience window open. The editor contains the full private source preview. Always check the selected Teams window.
5. Press **Control + Option + Command + B** to hide or show the audience image. While hidden you can reframe before showing the next view. **Control + Option + Command + F** centers a display region on the pointer. The menu bar also offers privacy controls.
6. Stop presenting in Teams, then press **Stop** in AW39 Switch to end the local capture. Hiding the audience leaves local preview active. Switching monitor layouts through this app stops active capture. Choose the source again and check the new framing. A resize or sleep can require you to show the view again.

The Mac can only frame windows and screens available to macOS. It cannot see the PC or USB-C input through the physical split. Use the Windows version for a Teams meeting on the PC.

## Verification and rebuilding

The included universal app contains an arm64 executable for Apple silicon and an Intel executable for the sharing tools. It was built on Windows. The package checks verify the two executables, operating system target, resource seal, code pages and executable permissions. The monitor engine was tested in simulation. The Mac hardware connection and a live Teams session still need a check on your setup.

On a Mac with Apple Command Line Tools installed, open **Source/build-mac.command** to compile locally with Apple's SDK. It runs the framing, monitor and simulated connection tests, signs and verifies a fresh build under **Source/dist**, and runs a sample-only check of the editor and audience output. The check does not switch the monitor or capture the desktop.

For a read-only monitor check from the extracted folder, use the following command in Terminal.

```sh
"./AW39 Switch.app/Contents/MacOS/AW39Switch" --usb-status
```

[Microsoft Teams sharing guide](https://support.microsoft.com/en-us/teams/meetings/present-content-in-microsoft-teams-meetings) · [Apple permissions guide](https://support.apple.com/guide/mac-help/control-access-to-screen-and-system-audio-recording-mchld6aa7d23/mac) · [Dell monitor layouts](https://dl.dell.com/content/manual37488095-alienware-39-5k-oled-gaming-monitor-aw3926qw-user-s-guide.pdf?language=en-us#page=56) · [Apple silicon DDC transport reference](https://github.com/waydabber/m1ddc)

The optional Mac monitor transport uses dynamically loaded IOAVService interfaces. These can change with macOS and depend on the display connection. It uses no helper daemon or network relay. See THIRD-PARTY.txt for attribution.
