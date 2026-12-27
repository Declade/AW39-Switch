using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using AwSwitch;

internal class CaptureTests
{
    // This test uses only its own WPF test pattern at the display edge. The shipped
    // app has no CreateForWindow call and uses the system picker instead.
    [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IItemFactory {
        [PreserveSig] int CreateForWindow(IntPtr hwnd,ref Guid iid,out IntPtr item);
        [PreserveSig] int CreateForMonitor(IntPtr monitor,ref Guid iid,out IntPtr item);
    }
    internal static GraphicsCaptureItem TestItem(Window ownWindow)
    {
        Guid iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        var factory=(IItemFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        IntPtr raw;
        Marshal.ThrowExceptionForHR(factory.CreateForWindow(new WindowInteropHelper(ownWindow).Handle, ref iid, out raw));
        try { return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(raw); }
        finally { Marshal.Release(raw); }
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int type,out int value,int size);
    private static void CheckExclusion(IntPtr handle)
    {
        // Inspect only the configuration of an unstarted display session.
        // No desktop frames are requested, copied or saved.
        Guid iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        var factory=(IItemFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        IntPtr raw;
        var monitor=MonitorFromWindow(handle,2);
        Marshal.ThrowExceptionForHR(factory.CreateForMonitor(monitor,ref iid,out raw));
        try {
            var item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(raw);
            Console.WriteLine("Display handle confirmed: "+(WindowsCapture.Monitor(item)==monitor));
            using (var device=WindowsCapture.NewDevice())
            using (var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,new Windows.Graphics.SizeInt32{Width=32,Height=32}))
            using (var session=pool.CreateCaptureSession(item)) {
                bool result=WindowsCapture.ExcludeFromThisDisplay(session,handle);
                Console.WriteLine("Unstarted display session confirmed window exclusion: "+result);
            }
        } finally { Marshal.Release(raw); }
    }

    private static async Task Capture()
    {
        var appWindow=new Window { Width=64, Height=40, Left=1, Top=1, WindowStyle=WindowStyle.None,
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, ShowActivated=false, Background=Brushes.DarkBlue, Title="AW39 test pattern" };
        var pattern=new Border { Background=Brushes.LimeGreen, Margin=new Thickness(10,8,10,8) };
        appWindow.Content=pattern;
        appWindow.Show();
        try {
            await Task.Delay(400);
            IntPtr handle=new WindowInteropHelper(appWindow).Handle;
            int cloak;
            DwmGetWindowAttribute(handle,14,out cloak,4);
            Console.WriteLine("Pattern shown at {0},{1}, cloaked {2}, work area {3}",appWindow.Left,appWindow.Top,cloak,SystemParameters.WorkArea);
            var item=TestItem(appWindow);
            Console.WriteLine("Created test window. WGC source size: "+item.Size.Width+" x "+item.Size.Height);
            Console.WriteLine("Window handle confirmed: "+(AwSwitch.WindowsCapture.SourceWindow(item)==new WindowInteropHelper(appWindow).Handle));
            var startSize=item.Size;
            var green=new TaskCompletionSource<bool>();
            var red=new TaskCompletionSource<bool>();
            var changed=new TaskCompletionSource<bool>();
            var resized=new TaskCompletionSource<bool>();
            using(var capture=new AwSwitch.WindowsCapture(item)){
                int count=0;
                capture.Received+=(data,w,h)=>{
                    int offset=(w*(h/2)+w/2)*4;
                    if (++count<=4) Console.WriteLine("Frame "+w+"x"+h+" center RGB "+data[offset+2]+"/"+data[offset+1]+"/"+data[offset]);
                    if (data[offset+1]>140 && data[offset+2]<100) green.TrySetResult(true);
                    if (data[offset+2]>175 && data[offset+1]<80) red.TrySetResult(true);
                    if (w==startSize.Width && h==startSize.Height) return;
                    if (changed.Task.IsCompleted && data[offset+2]>175 && data[offset+1]<80) resized.TrySetResult(true);
                };
                capture.Resized+=()=>{ Console.WriteLine("Resize observed."); changed.TrySetResult(true); };
                capture.Ended+=s=>{ Console.Error.WriteLine(s); green.TrySetResult(false); red.TrySetResult(false); resized.TrySetResult(false); };
                capture.Start();
                await Task.Delay(130);
                pattern.Background=Brushes.Lime;
                appWindow.UpdateLayout();
                await Expect(green.Task,"first frame");
                pattern.Background=Brushes.Red;
                await Expect(red.Task,"next frame");
                appWindow.Height=52;
                await Expect(resized.Task,"resize");
            }
            if (WindowsCapture.Picker(handle)==null) throw new Exception("Picker initialization failed.");
            Console.WriteLine("Initialized the system picker with our test window.");
            CheckExclusion(handle);
            using (var guide=new FrameGuide()) {
                var testArea=new System.Drawing.Rectangle(1,1,64,52);
                bool ok=guide.Position(testArea,3,false);
                Console.WriteLine("Private region border supported: "+ok);
                if (ok && (!guide.Visible || !guide.Region.IsVisible(1,1) || guide.Region.IsVisible(30,25) ||
                    !guide.Position(testArea,3,true))) throw new Exception("Click-through guide is not hollow.");
                guide.Hide();
            }
            await Editor.TestAudience(appWindow);
        } finally {appWindow.Close();}
    }
    internal static async Task Expect(Task<bool> task,string reason)
    {
        if (await Task.WhenAny(task,Task.Delay(6000))!=task || !task.Result) throw new Exception("Could not verify "+reason);
    }
    [STAThread] public static int Main()
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.Startup+=async delegate {
            try { await Capture(); Console.WriteLine("PASS: synthetic WGC source, colour changes and resize."); app.Shutdown(0); }
            catch(Exception e) { Console.Error.WriteLine(e); app.Shutdown(1); }
        };
        return app.Run();
    }
}
namespace AwSwitch
{
    internal sealed partial class Editor
    {
        internal static async Task TestAudience(Window source)
        {
            var ui=new Editor(null,null,Preferences.Defaults(),false);
            try {
                ui.Page(true);
                ui.hwnd=new WindowInteropHelper(ui.window).EnsureHandle();
                ui.UseSource(CaptureTests.TestItem(source));
                var delivered=new TaskCompletionSource<bool>();
                ui.capture.Received+=(data,w,h)=>{
                    int pos=((h/2)*w+w/2)*4;
                    if (data[pos+2]>175 && data[pos]<80) delivered.TrySetResult(true);
                };
                await CaptureTests.Expect(delivered.Task,"source reaching the editor");
                if (!ui.frame.Ready || !ui.windowSource || ui.frame.Visible || ui.audience!=null)
                    throw new Exception("Starting local capture made the picture public.");
                int x=ui.frame.Width/2, y=ui.frame.Height/2;
                ui.EditFrame(new Int32Rect(x-16,y-9,32,18),true);
                ui.Present();
                var output=ui.audience;
                output.MinWidth=output.MinHeight=0;
                output.ResizeMode=ResizeMode.NoResize;
                output.WindowStyle=WindowStyle.None;
                output.ShowActivated=false;
                output.ShowInTaskbar=false;
                output.WindowStartupLocation=WindowStartupLocation.Manual;
                output.Left=72; output.Top=1; output.Width=128; output.Height=72;
                output.Show();
                await Task.Delay(170);
                using(var receiver=new WindowsCapture(CaptureTests.TestItem(output))) {
                    var cropped=new TaskCompletionSource<bool>();
                    var privateView=new TaskCompletionSource<bool>();
                    var resumed=new TaskCompletionSource<bool>();
                    int stage=0;
                    receiver.Received+=(data,w,h)=>{
                        int pos=((h/4)*w+w/4)*4;
                        bool red=data[pos+2]>175 && data[pos+1]<80 && data[pos]<80;
                        if (stage==0 && red) cropped.TrySetResult(true);
                        if (stage==1 && data[pos]<70 && data[pos+1]<70 && data[pos+2]<70) privateView.TrySetResult(true);
                        if (stage==2 && red) resumed.TrySetResult(true);
                    };
                    receiver.Start();
                    await CaptureTests.Expect(cropped.Task,"a second capturer receiving only the audience crop");
                    stage=1;
                    ui.Present();
                    await CaptureTests.Expect(privateView.Task,"audience hidden from second capturer");
                    stage=2;
                    ui.Present();
                    await CaptureTests.Expect(resumed.Task,"audience resumed in second capturer");
                    ui.PauseForSwitch();
                    if (ui.capture!=null || ui.frame.Visible || ui.live.Source!=null || ui.frame.Ready)
                        throw new Exception("Switch did not clear capture.");
                    if (ui.Get<TextBlock>("SourceTitle").ToolTip!=null) throw new Exception("Old source name remained in tooltip.");
                    Console.WriteLine("PASS: synthetic app window → editor crop → audience window → independent capture, hide, resume and stop on switch.");
                }
            } finally { ui.window.Close(); }
        }
    }
}
