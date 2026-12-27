using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle,uint msg,IntPtr wp,IntPtr lp);

        private async Task TrayChecks(EmulatedPanel device)
        {
            StartDesktop("tray",null);
            await Idle();
            Verify(tray.Visible && !window.IsVisible,"hidden tray startup");
            Verify(device.Calls.Count==0,"no side effects on startup");
            Console.WriteLine("Registered layout shortcuts: " + String.Join(", ",new[]{0,1,2,3,4,9}.Select(i=>ShortcutText(i))));
            probeHub=()=>device.Hub;
            heldKeys=()=>false;
            if (stackKey) {
                SendMessage(hwnd, WM_HOTKEY,(IntPtr)(BaseId+9),IntPtr.Zero);
                await Idle();
                Verify(device.Current.Mode==Layout.StackRight && device.Current.Input(2)==Port.HDMI2 && !window.IsVisible,"global three sources");
                Full(); await Idle();
            }
            if (registered[1]) {
                // Exercise our own HWND only. Never synthesize desktop keystrokes.
                SendMessage(hwnd, WM_HOTKEY,(IntPtr)(BaseId+1),IntPtr.Zero);
                await Idle();
                Verify(device.Current.Mode==Layout.StackRight && device.Current.Input(2)==Port.HDMI2 && !window.IsVisible,"global preset");
                if (registered[0]) SendMessage(hwnd,WM_HOTKEY,(IntPtr)BaseId,IntPtr.Zero);
                else Full();
                await Idle();
                Verify(device.Current.Mode==Layout.Single,"global full screen");
            }
            tray.ContextMenuStrip.Items[3].PerformClick();
            await Idle();
            Verify(device.Current.Input(2)==Port.HDMI1 && device.Current.Mode==Layout.StackRight,"tray select");
            {
                tray.ContextMenuStrip.Items[8].PerformClick();
                await Idle();
                Verify(!device.Hub && device.Calls.Last()=="E7 FF00" && !window.IsVisible,"manual USB switch");
                tray.ContextMenuStrip.Items[8].PerformClick();
                await Idle();
                Verify(device.Hub && device.Current.Mode==Layout.StackRight,"tray USB return");
            }
            tray.ContextMenuStrip.Items[6].PerformClick();
            await Idle();
            Verify(device.Current.Mode==Layout.Single,"tray return");
            settings.Shortcuts=false;
            RegisterKeys();
            Verify(!registered.Any(x=>x) && !stackKey,"release shortcuts");
            Console.WriteLine("Passed tray and keyboard checks against simulated display.");
        }
        [STAThread] public static int TrayTest()
        {
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate {
                int code=0;
                Editor ui=null;
                try {
                    var p=new EmulatedPanel();
                    ui=new Editor(p,new SettingsStore(Path.GetTempPath()),Preferences.Defaults(),true);
                    await ui.TrayChecks(p);
                } catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); code=1; }
                finally {
                    if(ui!=null)ui.window.Close();
                    app.Shutdown(code);
                }
            };
            return app.Run();
        }
    }
    internal class TrayRunner { [STAThread] public static int Main() { return Editor.TrayTest(); } }
}
