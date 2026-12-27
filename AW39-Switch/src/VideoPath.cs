using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace AwSwitch
{
    // Query only the active CCD paths. No DDC transactions or display settings writes.
    // The target signal can differ from the desktop's logical or scaled resolution.
    internal sealed class VideoPath
    {
        public string Model, Identifier, Connection, Color;
        public uint Width, Height, DesktopWidth, DesktopHeight, Bits;
        public double Hz;
        public bool Available;

        public bool IsAW39 { get { return Model == "AW3926QW"; } }
        public string Summary()
        {
            string signal = Width + "x" + Height;
            if (Hz > 0) signal += " @ " + Hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
            if (Bits > 0) signal += " " + Bits + "-bit";
            if (!String.IsNullOrEmpty(Color)) signal += " " + Color;
            return Model + " " + Identifier + " " + Connection + " " + (Available ? signal : "reconnecting");
        }

        // LUID contains two 32-bit words. Its native alignment in PATH_INFO is 4.
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        private struct Path
        {
            public long SourceAdapter;
            public uint SourceId, SourceIndex, SourceStatus;
            public long Adapter;
            public uint Id, TargetIndex, Output, Rotation, Scaling, Numerator, Denominator;
            public uint Ordering, Available, Status, Flags;
        }
        [StructLayout(LayoutKind.Explicit, Size=64)]
        private struct Mode
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(16)] public uint DesktopWidth;
            [FieldOffset(20)] public uint DesktopHeight;
            [FieldOffset(32)] public uint Numerator;
            [FieldOffset(36)] public uint Denominator;
            [FieldOffset(40)] public uint Width;
            [FieldOffset(44)] public uint Height;
        }
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        private struct Header
        {
            public uint Type, Size;
            public long Adapter;
            public uint Id;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode, Pack=4)]
        private struct Target
        {
            public Header Header;
            public uint Flags, Technology;
            public ushort Manufacturer, Product;
            public uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Device;
        }
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        private struct AdvancedColor
        {
            public Header Header;
            public uint Flags, Encoding, Bits, Active;
        }
        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint n, [Out] Path[] paths, ref uint m, [Out] Mode[] modes, IntPtr topology);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] private static extern int GetName(ref Target target);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] private static extern int GetColor(ref AdvancedColor color);

        internal static List<VideoPath> Active()
        {
            const uint ActiveOnly=2;
            for (int attempt=0;attempt<3;attempt++) {
                uint n,m;
                int error=GetDisplayConfigBufferSizes(ActiveOnly,out n,out m);
                if (error!=0) throw Unavailable(error);
                if (n==0) return new List<VideoPath>();
                var paths=new Path[n];
                var modes=new Mode[m];
                error=QueryDisplayConfig(ActiveOnly,ref n,paths,ref m,modes,IntPtr.Zero);
                if (error==122) continue; // topology changed between the two calls
                if (error!=0) throw Unavailable(error);
                var result=new List<VideoPath>();
                for (int i=0;i<n;i++) {
                    var path=paths[i];
                    var target=new Target { Header=new Header { Type=2, Size=(uint)Marshal.SizeOf(typeof(Target)), Adapter=path.Adapter, Id=path.Id } };
                    int nameResult=GetName(ref target);
                    if (nameResult!=0) throw Unavailable(nameResult);
                    string[] parts=(target.Device ?? "").Split('#');
                    string model=target.Name;
                    if (model!="AW3926QW" && parts.Length>1 && parts[1].StartsWith("DEL",StringComparison.OrdinalIgnoreCase) &&
                        WindowsDdc.TargetPath(target.Device)) model="AW3926QW";
                    var view=new VideoPath {
                        Model=model, Identifier=parts.Length>1 ? parts[1] : "",
                        Connection=path.Output==10 ? "DisplayPort" : path.Output==5 ? "HDMI" : "Output "+path.Output,
                        Available=path.Available!=0 && (path.Flags&1)!=0
                    };
                    if (path.SourceIndex<m && modes[path.SourceIndex].Type==1) {
                        var source=modes[path.SourceIndex];
                        view.DesktopWidth=source.DesktopWidth; view.DesktopHeight=source.DesktopHeight;
                    }
                    if (path.TargetIndex<m && modes[path.TargetIndex].Type==2) {
                        var signal=modes[path.TargetIndex];
                        view.Width=signal.Width; view.Height=signal.Height;
                        if (signal.Denominator!=0) view.Hz=(double)signal.Numerator/signal.Denominator;
                    }
                    if (view.Hz==0 && path.Denominator!=0) view.Hz=(double)path.Numerator/path.Denominator;
                    view.Available &= view.Width!=0 && view.Height!=0 && view.DesktopWidth!=0 && view.DesktopHeight!=0;
                    var color=new AdvancedColor { Header=new Header { Type=15, Size=(uint)Marshal.SizeOf(typeof(AdvancedColor)), Adapter=path.Adapter, Id=path.Id } };
                    if (GetColor(ref color)==0) {
                        view.Color=color.Active==2 ? "HDR" : color.Active==1 ? "WCG" : "SDR";
                        view.Bits=color.Bits;
                    } else {
                        color.Header.Type=9;
                        color.Header.Size-=4;
                        if (GetColor(ref color)==0) {
                            view.Color=(color.Flags&2)!=0 ? "advanced color" : "SDR";
                            view.Bits=color.Bits;
                        }
                    }
                    result.Add(view);
                }
                return result;
            }
            throw Unavailable(122);
        }
        private static InvalidOperationException Unavailable(int error)
        {
            return new InvalidOperationException(error==5 ? "Use the local Windows session to check the AW39." :
                "Windows display paths are unavailable ("+error+").");
        }
    }
}
