using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private const int BaseId=0x539, WM_HOTKEY=0x0312;
        private IntPtr hwnd;
        private HwndSource source;
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon appIcon;
        private readonly bool[] registered=new bool[5];
        private bool stackKey;
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        private static bool UsbPressed()
        {
            return GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 || GetAsyncKeyState(4)<0 ||
                GetAsyncKeyState(5)<0 || GetAsyncKeyState(6)<0 || GetAsyncKeyState(0x10)<0 ||
                GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x12)<0 ||
                GetAsyncKeyState(0x5B)<0 || GetAsyncKeyState(0x5C)<0;
        }
        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        public void StartDesktop(string request, string warning)
        {
            hwnd=new WindowInteropHelper(window).EnsureHandle();
            source=HwndSource.FromHwnd(hwnd);
            source.AddHook(Hotkey);
            Microsoft.Win32.SystemEvents.SessionSwitch+=OnSessionChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerChanged;
            int dark=1;
            DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
            appIcon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            if (appIcon==null) appIcon=System.Drawing.SystemIcons.Application;
            window.Icon=Imaging.CreateBitmapSourceFromHIcon(appIcon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            tray=new Forms.NotifyIcon { Text="AW39 Switch", Icon=appIcon };
            tray.MouseClick += (o,e) => { if (e.Button==Forms.MouseButtons.Left) Reveal(); };
            RegisterKeys();
            Redraw();
            tray.Visible=true;
            if (request=="show" || request=="share") Reveal();
            if (request=="share") Page(true);
            if (request=="show" || request=="share" || request=="tray") Refresh(false); else Dispatch(request);
            if (!String.IsNullOrEmpty(warning)) {
                Reveal();
                MessageBox.Show(window,warning,"AW39 Switch",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        internal void Dispatch(string request)
        {
            if (request=="show") Reveal();
            else if (request=="share") { Reveal(); Page(true); }
            else if (request=="tray") Hide();
            else if (request=="full") Full();
            else if (request=="stack") Switch(Original,true);
            else if (request=="usb") SwitchUsb();
            else if (request.StartsWith("slot")) Switch(request[4]-'1',true);
        }

        private void RegisterKeys()
        {
            if (!interactive || hwnd==IntPtr.Zero) return;
            for (int i=0; i<registered.Length; i++) {
                if (registered[i]) UnregisterHotKey(hwnd,BaseId+i);
                // MOD_CONTROL | MOD_ALT | MOD_NOREPEAT
                registered[i]=settings.Shortcuts && RegisterHotKey(hwnd,BaseId+i,0x4003,(uint)(0x30+i));
            }
            if (stackKey) UnregisterHotKey(hwnd,BaseId+9);
            stackKey=settings.Shortcuts && RegisterHotKey(hwnd,BaseId+9,0x4003,0x39);
            SharingHotkeys();
        }
        private bool ShortcutReady(int n) { return settings.Shortcuts && (!interactive || (n==9 ? stackKey : registered[n])); }
        private string ShortcutText(int n)
        {
            if (!settings.Shortcuts) return "Shortcuts off";
            return ShortcutReady(n) ? "Ctrl + Alt + "+n : "Shortcut in use";
        }
        private Brush ShortcutColor(int n) { return !settings.Shortcuts || ShortcutReady(n) ? Muted : Warn; }
        private string ShortcutSummary()
        {
            if (registered.All(x=>x) && stackKey) return "Shortcuts are available while AW39 Switch is running, including in the tray.";
            return "A shortcut is already in use. Use the tray menu or close the conflicting app, then turn shortcuts off and on.";
        }
        private IntPtr Hotkey(IntPtr ptr,int msg,IntPtr wp,IntPtr lp,ref bool handled)
        {
            int id=unchecked((int)wp.ToInt64())-BaseId;
            if (msg==WM_HOTKEY && id>=0 && id<registered.Length && registered[id]) {
                handled=true;
                if (id==0) Full(); else Switch(id-1,true);
            }
            if (msg==WM_HOTKEY && id==9 && stackKey) {
                handled=true;
                Switch(Original,true);
            }
            if (msg==WM_HOTKEY && id==10 && blankKey) {
                handled=true;
                if (frame.Visible || (!Modal && !busy)) Present();
            }
            if (msg==WM_HOTKEY && id==11 && focusKey && !Modal) {
                handled=true;
                PointerFrame();
            }
            if (msg==0x0219) nextHubCheck=0; // WM_DEVICECHANGE, no writes from a device notification
            if (msg==0x007E) {
                DisplayChanged();
                if (capture!=null) InterruptShare();
            }
            return IntPtr.Zero;
        }
        private void DisplayChanged()
        {
            var display=panel as WindowsDdc;
            if (display!=null) display.DisplayChanged();
            FollowDisplayChanged();
        }
        private void OnSessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e)
        {
            switch (e.Reason) {
                case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
                case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
                case Microsoft.Win32.SessionSwitchReason.SessionLogon: sessionAway=false;break;
                case Microsoft.Win32.SessionSwitchReason.SessionLock:
                case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
                case Microsoft.Win32.SessionSwitchReason.RemoteConnect:
                case Microsoft.Win32.SessionSwitchReason.SessionLogoff: sessionAway=true;break;
            }
            DisplayChanged();
            if (e.Reason!=Microsoft.Win32.SessionSwitchReason.SessionUnlock) InterruptShare();
        }
        private void OnPowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode==Microsoft.Win32.PowerModes.Resume) { sleeping=false; DisplayChanged(); }
            if (e.Mode==Microsoft.Win32.PowerModes.Suspend) { sleeping=true; FollowDisplayChanged(); InterruptShare(); }
        }
        private void InterruptShare()
        {
            if (ending || window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send,new Action(delegate {
                if (ending || !shareInitialized) return;
                PauseForSwitch();
                Message("Screen or session changed. Check the source before sharing again.");
                UpdateTray();
            }));
        }

        private void UpdateTray()
        {
            if (tray==null) return;
            if (tray.ContextMenuStrip!=null && tray.ContextMenuStrip.Visible) return;
            var old=tray.ContextMenuStrip;
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Open AW39 Switch",null,delegate { Reveal(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            for(int j=0;j<settings.Presets.Length;j++) {
                int slot=j;
                var entry=new Forms.ToolStripMenuItem((slot+1)+"   "+settings.Presets[j].Name.Replace("&","&&"));
                entry.Checked=Active(settings.Presets[slot]);
                if (ShortcutReady(j+1)) entry.ShortcutKeyDisplayString="Ctrl+Alt+"+(slot+1);
                entry.Click += delegate { Switch(slot,true); };
                menu.Items.Add(entry);
            }
            var home=new Forms.ToolStripMenuItem("Full screen  ·  "+settings.Home.Label());
            if (ShortcutReady(0)) home.ShortcutKeyDisplayString="Ctrl+Alt+0";
            home.Checked=last!=null && last.Mode==Layout.Single && last.Main==settings.Home;
            home.Click += delegate { Full(); };
            menu.Items.Add(home);
            var original=new Forms.ToolStripMenuItem("Three sources  ·  DP, USB-C, HDMI 2");
            if (ShortcutReady(9)) original.ShortcutKeyDisplayString="Ctrl+Alt+9";
            original.Checked=Active(Preferences.ThreeSources());
            original.Click+=delegate { Switch(Original,true); };
            menu.Items.Add(original);
            var usb=new Forms.ToolStripMenuItem("Switch USB  ·  mouse and keyboard");
            usb.ToolTipText="Moves the whole monitor hub. Eject USB drives first.";
            usb.Click+=delegate { SwitchUsb(); };
            menu.Items.Add(usb);
            var follow=new Forms.ToolStripMenuItem("Follow mouse") {Checked=settings.FollowMouse};
            follow.Enabled=!busy && !Modal;
            follow.Click+=delegate { EnableFollow(!settings.FollowMouse); };
            menu.Items.Add(follow);
            menu.Items.Add("Check keyboard and mouse",null,delegate { CheckUsb(); });
            menu.Items.Add("Display check",null,delegate { ShowDisplayCheck(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Teams sharing",null,delegate { Reveal(); Page(true); });
            if (audience!=null) {
                var toggle=new Forms.ToolStripMenuItem(frame.Visible?"Hide audience view":"Show audience view");
                toggle.Enabled=frame.Ready && !picking;
                toggle.Click+=delegate { Present(); };
                menu.Items.Add(toggle);
            }
            if (capture!=null || audience!=null)
                menu.Items.Add("Stop ShareFrame",null,delegate { StopSharing(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit",null, delegate { window.Close(); });
            tray.ContextMenuStrip=menu;
            if (old!=null) old.Dispose();
        }
        private void Hide()
        {
            if (interactive && !Modal && tray!=null && tray.Visible) window.Hide();
        }
        private void Reveal()
        {
            if (window.WindowState==WindowState.Minimized) window.WindowState=WindowState.Normal;
            if (!window.IsVisible) window.Show();
            window.Activate();
            if (shareInitialized && Get<Grid>("Sharing").Visibility==Visibility.Visible) Paint(true);
        }
        private void ReleaseDesktop()
        {
            timer.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch-=OnSessionChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerChanged;
            for(int j=0;j<registered.Length;j++)
                if (registered[j]) UnregisterHotKey(hwnd,BaseId+j);
            if (stackKey) UnregisterHotKey(hwnd,BaseId+9);
            if (source!=null) source.RemoveHook(Hotkey);
            if (tray!=null) {
                tray.Visible=false;
                if (tray.ContextMenuStrip!=null) tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                tray=null;
            }
            if (appIcon!=null) appIcon.Dispose();
        }
    }
}
