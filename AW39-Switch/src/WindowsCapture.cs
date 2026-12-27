using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace AwSwitch
{
    // One session per explicitly chosen source. There is no file writer or audio path.
    internal sealed class WindowsCapture : IDisposable
    {
        [ComImport, Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IInitializeWithWindow { void Initialize(IntPtr hwnd); }

        [ComImport, Guid("33274D14-A076-4048-8416-747E9B04DB7B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMonitorItem { IntPtr GetMonitor(); }

        [ComImport, Guid("38E4C48B-94E6-4C44-9CFA-968193316C0C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWindowItem { IntPtr GetWindow(); }

        [DllImport("d3d11.dll", ExactSpelling=true)]
        private static extern int D3D11CreateDevice(IntPtr adapter, uint type, IntPtr software, uint flags,
            IntPtr levels, uint count, uint sdkVersion, out IntPtr device, out uint level, out IntPtr context);

        [DllImport("d3d11.dll", ExactSpelling=true)]
        private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr winrt);

        [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint flag);

        internal static bool SetPrivateControls(IntPtr hwnd, bool exclude)
        {
            return hwnd!=IntPtr.Zero && SetWindowDisplayAffinity(hwnd,exclude ? 0x11u : 0u);
        }

        internal static GraphicsCapturePicker Picker(IntPtr owner)
        {
            if (!GraphicsCaptureSession.IsSupported())
                throw new InvalidOperationException("Windows Graphics Capture is unavailable on this computer.");
            var picker=new GraphicsCapturePicker();
            ((IInitializeWithWindow)(object)picker).Initialize(owner);
            return picker;
        }

        internal static async Task<GraphicsCaptureItem> Pick(IntPtr owner)
        {
            return await Picker(owner).PickSingleItemAsync();
        }

        internal static IntPtr Monitor(GraphicsCaptureItem source)
        {
            try {
                var info=(object)source as IMonitorItem;
                return info==null?IntPtr.Zero:info.GetMonitor();
            } catch (COMException) { return IntPtr.Zero; }
        }

        internal static IntPtr SourceWindow(GraphicsCaptureItem source)
        {
            try {
                var info=(object)source as IWindowItem;
                return info==null?IntPtr.Zero:info.GetWindow();
            } catch (COMException) { return IntPtr.Zero; }
        }

        [DllImport("ext-ms-win-windowing-external-l1-1-0.dll",ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int GetWindowIdFromWindow(IntPtr handle,out WindowId id);

        // The display-session exclusion API postdates some Windows SDKs.
        // Query it at runtime, and keep the output shareable by other apps.
        internal static bool ExcludeFromThisDisplay(GraphicsCaptureSession active,IntPtr output)
        {
            if (active==null) return false;
            try {
                var type=Type.GetType("Windows.Graphics.Capture.IDisplayGraphicsCaptureSession, Windows.Graphics.Capture, ContentType=WindowsRuntime",false);
                if (type==null || !type.IsInstanceOfType(active)) return false;
                WindowId id=new WindowId();
                if (output!=IntPtr.Zero && (GetWindowIdFromWindow(output,out id)<0 || id.Value==0)) return false;
                var ids=output==IntPtr.Zero ? new WindowId[0] : new [] {id};
                type.GetMethod("SetWindowExclusionList").Invoke(active,new object[]{ids});
                var applied=type.GetMethod("GetWindowExclusionList").Invoke(active,null) as IReadOnlyList<WindowId>;
                return applied!=null && applied.Count==ids.Length && (ids.Length==0 || applied[0].Value==id.Value);
            } catch (Exception ex) {
                System.Diagnostics.Debug.WriteLine(ex.GetBaseException().Message);
                return false;
            }
        }
        private IntPtr outputWindow;
        internal bool OutputExcluded { get; private set; }
        internal void ExcludeAudience(IntPtr target)
        {
            if (target==IntPtr.Zero && outputWindow==IntPtr.Zero) return;
            outputWindow=target;
            bool applied=ExcludeFromThisDisplay(session,target);
            OutputExcluded=target!=IntPtr.Zero && applied;
        }

        internal static IDirect3DDevice NewDevice()
        {
            IntPtr native=IntPtr.Zero, dxgi=IntPtr.Zero, winrt=IntPtr.Zero, context=IntPtr.Zero;
            uint level;
            try {
                // D3D11_CREATE_DEVICE_BGRA_SUPPORT, hardware first and then WARP.
                int hr=D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out native,out level,out context);
                if (hr<0) hr=D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,32,IntPtr.Zero,0,7,out native,out level,out context);
                Marshal.ThrowExceptionForHR(hr);
                var iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native,ref iid,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out winrt));
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(winrt);
            } finally {
                if (winrt!=IntPtr.Zero) Marshal.Release(winrt);
                if (dxgi!=IntPtr.Zero) Marshal.Release(dxgi);
                if (context!=IntPtr.Zero) Marshal.Release(context);
                if (native!=IntPtr.Zero) Marshal.Release(native);
            }
        }

        private const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
        private readonly DispatcherTimer timer;
        private readonly Dispatcher dispatcher;
        private readonly GraphicsCaptureItem item;
        private IDirect3DDevice device;
        private Direct3D11CaptureFramePool pool;
        private GraphicsCaptureSession session;
        private bool copying, disposed, closed;
        private SizeInt32 size;
        private byte[] pixels;

        internal event Action<byte[],int,int> Received;
        internal event Action Resized;
        internal event Action<string> Ended;

        internal WindowsCapture(GraphicsCaptureItem selected)
        {
            item=selected;
            dispatcher=Dispatcher.CurrentDispatcher;
            timer=new DispatcherTimer(DispatcherPriority.Background,dispatcher);
            timer.Interval=TimeSpan.FromMilliseconds(50);
            timer.Tick+=Next;
        }

        internal void Start()
        {
            try {
                size=item.Size;
                CheckSize(size);
                device=NewDevice();
                item.Closed+=ItemClosed;
                StartFrames();
                timer.Start();
            } catch { Dispose(); throw; }
        }
        private void StartFrames()
        {
            if (session!=null) {session.Dispose(); session=null;}
            if (pool!=null) {pool.Dispose(); pool=null;}
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,2,size);
            session=pool.CreateCaptureSession(item);
            ExcludeAudience(outputWindow);
            session.StartCapture();
        }

        private static void CheckSize(SizeInt32 value)
        {
            if(value.Width<1 || value.Height<1 || (long)value.Width*value.Height>36000000)
                throw new InvalidOperationException("This source has no picture or exceeds 36 megapixels. Choose a smaller window.");
        }
        private void ItemClosed(GraphicsCaptureItem sender,object unused)
        {
            if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(()=>Fail("The selected source closed.")));
        }
        private void Fail(string reason)
        {
            if (disposed) return;
            var ended=Ended;
            Dispose();
            if (ended!=null) ended(reason);
        }

        // A single outstanding GPU copy bounds memory. Drop queued frames instead of
        // presenting them after the user pauses, resizes the source, or changes layout.
        private async void Next(object sender,EventArgs args)
        {
            if (copying || disposed) return;
            copying=true;
            try {
                SizeInt32 nextSize;
                using (var frame=pool.TryGetNextFrame()) {
                    if (frame==null) return;
                    nextSize=frame.ContentSize;
                    CheckSize(nextSize);
                    if (nextSize.Width==size.Width && nextSize.Height==size.Height) {
                        using(var bitmap=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface)) {
                            if (disposed) return;
                            if (bitmap.PixelWidth!=size.Width || bitmap.PixelHeight!=size.Height)
                                throw new InvalidOperationException(String.Format("The selected picture changed. Got {0} × {1}, expected {2} × {3}. Choose it again.",bitmap.PixelWidth,bitmap.PixelHeight,size.Width,size.Height));
                            int bytes=checked(size.Width*size.Height*4);
                            if (pixels==null || pixels.Length!=bytes) pixels=new byte[bytes];
                            bitmap.CopyToBuffer(pixels.AsBuffer());
                            if (Received!=null) Received(pixels,size.Width,size.Height);
                        }
                        return;
                    }
                }
                if (Resized!=null) Resized();
                size=nextSize;
                // Recreate alone can leave a static, newly resized window with no
                // fresh frames. A new session requests a clean first frame as well.
                StartFrames();
                pixels=null;
            } catch (Exception e) { Fail(e.GetBaseException().Message); }
            finally {
                copying=false;
                if (disposed) Release();
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            timer.Stop();
            timer.Tick-=Next;
            item.Closed-=ItemClosed;
            if (!copying) Release();
        }
        private void Release()
        {
            if (closed) return;
            closed=true;
            if(session!=null) session.Dispose();
            if(pool!=null) pool.Dispose();
            if(device!=null) device.Dispose();
            session=null; pool=null; device=null; pixels=null;
        }
    }
}
