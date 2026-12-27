using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace AwSwitch
{
    internal sealed class WindowsDdc : IPanel
    {
        private const string Model = "AW3926QW";
        // The EDID changes when the PC gets half the panel. Keep each verified
        // device path for this process only. The live EDID is still checked every time.
        private readonly Dictionary<string, Features> verified = new Dictionary<string, Features>(StringComparer.OrdinalIgnoreCase);
        private readonly ReconnectGuard link=new ReconnectGuard();
        private int readRevision=-1;
        private string readPath;
        public void DisplayChanged() { link.Changed(); }
        public Features Supported { get; private set; }
        public string Screen { get; private set; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public uint Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint State;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Interface;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Physical
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        }

        private sealed class Candidate
        {
            public IntPtr Monitor;
            public string Path, Name;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr context, IntPtr rectangle, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string name, uint index, ref DisplayDevice device, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);
        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr context, IntPtr clip, MonitorCallback callback, IntPtr parameter);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] Physical[] monitors);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool DestroyPhysicalMonitors(uint count, Physical[] monitors);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetCapabilitiesStringLength(IntPtr monitor, out uint length);
        [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr monitor, [Out] StringBuilder info, uint length);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, out int type, out uint current, out uint maximum);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

        internal static bool IsTarget(byte[] edid)
        {
            if (edid == null || edid.Length < 128) return false;
            for (int position = 54; position <= 108; position += 18) {
                if (edid[position] == 0 && edid[position + 1] == 0 && edid[position + 2] == 0
                    && edid[position + 3] == 0xFC &&
                    Encoding.ASCII.GetString(edid, position + 5, 13).Trim('\0', ' ', '\n', '\r') == Model) return true;
            }
            return false;
        }

        internal static bool TargetPath(string path)
        {
            // Read only the active device's display name, not a stale Windows display number.
            string[] parts = path.Split('#');
            if (parts.Length < 3 || !parts[1].StartsWith("DEL", StringComparison.OrdinalIgnoreCase)) return false;
            string key = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\DISPLAY\" +
                parts[1] + @"\" + parts[2] + @"\Device Parameters";
            return IsTarget(Registry.GetValue(key, "EDID", null) as byte[]);
        }

        private static Candidate Locate()
        {
            var candidates = new List<Candidate>();
            string reason = null;
            bool ok = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, IntPtr r, IntPtr data) {
                // Never let a managed exception cross the native callback boundary.
                try {
                    var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (!GetMonitorInfo(h, ref info)) return true;
                    var dev = new DisplayDevice { Size = (uint)Marshal.SizeOf(typeof(DisplayDevice)) };
                    int active = 0;
                    string found = null;
                    for (uint j = 0; EnumDisplayDevices(info.Device, j, ref dev, 1); j++) {
                        if ((dev.State & 1) == 0) continue;
                        active++;
                        if (TargetPath(dev.Interface)) found = dev.Interface;
                    }
                    if (found != null) {
                        if (active != 1) reason = "The AW39 is mirrored. Use Extend before switching.";
                        candidates.Add(new Candidate { Monitor = h, Path = found, Name = info.Device });
                    }
                    return true;
                } catch (Exception ex) {
                    reason = "Could not verify the AW39 identity. " + ex.Message;
                    return false;
                }
            }, IntPtr.Zero);
            Layouts.Check(reason == null, reason);
            Layouts.Check(ok && candidates.Count != 0, "No active AW3926QW found. Wake the monitor and check its video cable.");
            Layouts.Check(candidates.Count == 1, "Multiple AW3926QW displays are active. Cannot select one safely.");
            return candidates[0];
        }

        internal sealed class DdcFailure : InvalidOperationException
        {
            public readonly uint Error;
            internal DdcFailure(string action,uint error)
                : base(String.Format("AW39 {0} failed (0x{1:X8}). Close the on-screen menu and check Others > DDC/CI.",action,error))
            {
                Error=error;
            }
        }
        private static DdcFailure Failure(string action)
        {
            return new DdcFailure(action,unchecked((uint)Marshal.GetLastWin32Error()));
        }
        internal static T ReadReply<T>(Func<T> read,Action<int> wait)
        {
            // The AW39 sometimes returned an invalid DDC packet just as USB-C
            // took over. Only retry GETs with a malformed command/length/checksum.
            // A SET is never passed through this wrapper.
            for (int attempt=0;;attempt++) {
                try { return read(); }
                catch (DdcFailure e) {
                    if (attempt>=2 || e.Error<0xC0262589u || e.Error>0xC026258Bu) throw;
                    wait(180*(attempt+1));
                }
            }
        }

        private static Features Detect(IntPtr handle)
        {
            uint size;
            if (!GetCapabilitiesStringLength(handle, out size)) throw Failure("capability check");
            Layouts.Check(size > 0 && size <= 65536, "Missing or invalid DDC capability list.");
            var text = new StringBuilder((int)size);
            if (!CapabilitiesRequestAndCapabilitiesReply(handle, text, size)) throw Failure("capability check");
            return new Features(text.ToString());
        }

        private T WithDisplay<T>(Func<IntPtr,Candidate,T> action)
        {
            // Reacquire on every operation. A mode change may invalidate both Windows handles.
            Candidate c = Locate();
            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(c.Monitor, out count)) throw Failure("enumeration");
            Layouts.Check(count == 1, "The AW39 must have one physical target.");
            var monitors = new Physical[count];
            if (!GetPhysicalMonitorsFromHMONITOR(c.Monitor, count, monitors)) throw Failure("connection");
            try {
                IntPtr handle = monitors[0].Handle;
                Features caps;
                if (!verified.TryGetValue(c.Path, out caps)) {
                    // A tiny read fails fast while the display link is retraining.
                    ReadCode(handle, Feature.Layout);
                    caps = ReadReply(()=>Detect(handle),Thread.Sleep);
                    verified.Add(c.Path, caps);
                }
                Supported = caps;
                Screen = c.Name;
                return action(handle,c);
            } finally { DestroyPhysicalMonitors(count, monitors); }
        }

        public void Invalidate() { verified.Clear(); }

        private static int ReadCode(IntPtr handle, Feature which)
        {
            return ReadReply(()=> {
                uint value, maximum;
                int kind;
                if (!GetVCPFeatureAndVCPFeatureReply(handle, (byte)which, out kind, out value, out maximum))
                    throw Failure("read of " + which.ToString());
                return (int)value;
            },Thread.Sleep);
        }

        public PanelState Read()
        {
            readPath=null;
            int current=link.WaitStable();
            return WithDisplay((h,c) => {
                var state=new PanelState(ReadCode(h, Feature.Layout),ReadCode(h, Feature.Main),ReadCode(h, Feature.Others));
                if (link.Revision!=current) throw new InvalidOperationException("The Windows display changed during the monitor read. Refresh after it reconnects.");
                readRevision=current;
                readPath=c.Path;
                return state;
            });
        }

        public int ReadUsb()
        {
            return WithDisplay((h,c) => {
                Layouts.Check(Supported.UsbSwitch, "The monitor did not advertise USB Switch.");
                return ReadCode(h, Feature.Usb);
            });
        }

        public void Write(Feature feature, int value)
        {
            WriteChecked(feature,value,null);
        }
        // The extra E7 read itself takes ~60 ms here. Recheck the crossing
        // after that read, as close as possible to the hardware command.
        internal bool WriteChecked(Feature feature,int value,Func<bool> confirm)
        {
            return WithDisplay((h,c) => {
                Supported.ValidateWrite(feature, value);
                if (feature==Feature.Usb) ReadCode(h,feature);
                if (confirm!=null && !confirm()) {readPath=null;return false;}
                if (readRevision!=link.Revision || !String.Equals(readPath,c.Path,StringComparison.OrdinalIgnoreCase))
                    throw new DisplayInterrupted("The Windows display changed before the command. No further changes sent. Refresh to see the current layout.");
                readPath=null;
                try {
                    if (!SetVCPFeature(h, (byte)feature, (uint)value)) throw Failure("change of " + feature.ToString());
                } finally {
                    if (feature!=Feature.Usb) link.Changed(feature==Feature.Layout || feature==Feature.Swap ? 1200 : feature==Feature.Main ? 800 : 400);
                }
                return true;
            });
        }
        public void Pause(int milliseconds) { Thread.Sleep(milliseconds); }
    }
}
