using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace AwSwitch
{
    // Do not use the layout engine's rollback logic. E7 FF00 is a momentary
    // action. A retry could undo a successful switch after a missed reply.
    internal static class UsbHandoff
    {
        internal const int Toggle=0xFF00;
        internal sealed class Result
        {
            internal PanelState State;
            internal bool Verified;
            internal bool Cancelled;
            internal bool BlockedByStorage;
            internal bool? Local;
            internal string Message;
        }

        internal static string Blocked(PanelState state, Features features)
        {
            if (state==null || features==null) return "Wake the AW39 and check DDC/CI.";
            if (!features.UsbSwitch) return "This AW39 did not advertise USB Switch. Check the monitor menu.";
            if (state.Mode==Layout.Single || !state.Includes(Port.DisplayPort) || !state.Includes(Port.USBC))
                return "USB Switch needs an active split with DisplayPort and USB-C. The layout was left alone.";
            Port sender=(Port)(state.FirstRaw>>8);
            if (sender!=0 && sender!=Port.DisplayPort) return "This PC must control the AW39 over DisplayPort for USB Switch.";
            var ports=Enumerable.Range(0,state.Mode.Count()).Select(state.Input).ToArray();
            if (ports.Any(p=>!features.Accepts(p)) || ports.Distinct().Count()!=ports.Length)
                return "The monitor reported unexpected inputs. Check the split and try again.";
            return null;
        }

        internal static Result Run(IPanel panel, Func<bool?> probe,PanelState expected=null,Func<bool> stillAtEdge=null,
            Action sent=null,Func<string> storageWarning=null)
        {
            var engine=new SwitchEngine(panel);
            PanelState before;
            try { before=engine.Status(); }
            catch (InvalidOperationException) {
                if (expected==null) throw;
                return new Result{Cancelled=true,Message="No USB request sent. Rechecking the monitor connection."};
            }
            if (expected!=null && !expected.Matches(before))
                return new Result{ State=before, Cancelled=true, Message="Layout changed. Checked the new divider without moving USB." };
            string reason=Blocked(before,panel.Supported);
            if (reason!=null) return new Result{ State=before, Message=reason };
            bool? previous=probe();
            if (expected!=null && (previous!=true || stillAtEdge==null || !stillAtEdge()))
                return new Result{ State=before, Cancelled=true, Message="USB stayed put. Cross the divider again when ready." };
            panel.Supported.ValidateWrite(Feature.Usb,Toggle);
            // The read value of E7 is a persistent map, not the current owner.
            // Observe the monitor's USB device locally instead of guessing from E7.
            string error=null;
            try {
                var hardware=panel as WindowsDdc;
                if (hardware!=null) storageWarning=WindowsHub.StorageWarning;
                string warning=null;
                Func<bool> confirm=delegate {
                    if (storageWarning!=null) {
                        if (!previous.HasValue) warning=WindowsHub.Unknown;
                        else if (previous.Value) warning=storageWarning();
                        if (warning!=null || probe()!=previous) return false;
                    }
                    return expected==null || stillAtEdge();
                };
                // Run the storage check after the last E7 read. No drive is opened,
                // ejected or queried for data. A cancellation never retries a toggle.
                bool allowed=hardware!=null ? hardware.WriteChecked(Feature.Usb,Toggle,confirm) : confirm();
                if (!allowed) return new Result{State=before,Cancelled=true,BlockedByStorage=warning!=null,
                    Message=warning??"USB stayed put. Check the hub and cross again."};
                if (hardware==null) panel.Write(Feature.Usb,Toggle);
            }
            catch (InvalidOperationException e) { error=e.Message; }
            if (error==null && sent!=null) sent();
            int stable=0;
            // This AW39 took 5.7 s to disappear from Windows in a live split.
            // Stop as soon as we have two samples, allow up to 10 s for PnP.
            for (int i=0;i<80 && stable<2;i++) {
                panel.Pause(previous.HasValue ? 125 : 350);
                if (!previous.HasValue) break;
                bool? current=probe();
                stable=current.HasValue && current!=previous ? stable+1 : 0;
            }
            PanelState after;
            try { after=engine.Status(); }
            catch (InvalidOperationException) {
                return new Result { Message="Could not verify the picture after the USB request. Check the AW39. No retry was sent." };
            }
            if (!before.Matches(after))
                return new Result { State=after, Message="The AW39 reported a different picture after the USB request. No further commands were sent." };
            if (stable<2)
                return new Result { State=after, Message=error==null ?
                    "Picture unchanged. USB movement could not be verified. Check the receivers or use PIP/PBP → USB Switch." :
                    "USB Switch was not confirmed. No retry was sent. "+error };
            return new Result { State=after, Verified=true, Local=!previous, Message=previous==true ?
                "Windows released the AW39 hub. Check the mouse on the Mac. Picture unchanged." :
                "Windows received the AW39 hub. Picture unchanged." };
        }
    }

    internal static class WindowsHub
    {
        // Only present USB nodes, excluding ghosts retained across KVM changes.
        // Match the built-in Alienware device on the AW3926QW's USB 2 companion,
        // not an arbitrary Realtek hub or the user's choice of receiver.
        private const uint PresentUsb=0x100 | 1;
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_List_Size(out uint size,string filter,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_List(string filter,[Out] char[] buffer,uint size,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern uint CM_Locate_DevNode(out uint node,string id,uint flags);
        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern uint CM_Get_DevNode_Registry_Property(uint node,uint property,out uint type,
            [Out] char[] buffer,ref uint bytes,uint flags);
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey {internal Guid format; internal uint id;}
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern uint CM_Get_DevNode_Property(uint node,ref PropertyKey property,out uint type,
            out Guid value,ref uint bytes,uint flags);

        private const string Marker=@"USB\VID_187C&PID_1021\";
        private static string[] Present()
        {
            uint length;
            if (CM_Get_Device_ID_List_Size(out length,"USB",PresentUsb)!=0 || length<1 || length>1048576) return null;
            var ids=new char[length];
            if (CM_Get_Device_ID_List("USB",ids,length,PresentUsb)!=0) return null;
            return new string(ids).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        }
        internal static bool? IsHere()
        {
            var ids=Present();
            if (ids==null) return null;
            int count=ids.Count(v=>v.StartsWith(Marker,StringComparison.OrdinalIgnoreCase));
            return count>1 ? (bool?)null : count==1;
        }

        private static uint ParentOf(string id)
        {
            uint node,parent;
            return CM_Locate_DevNode(out node,id,0)==0 && CM_Get_Parent(out parent,node,0)==0 ? parent : 0;
        }
        internal const string Unknown="USB switch paused. Could not check the monitor hub for storage. Check USB and try again.";
        internal const string Drive="USB switch paused. Safely eject and unplug storage from the AW39, then try again.";
        private static Guid Container(uint node)
        {
            var property=new PropertyKey{format=new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"),id=2};
            uint type,bytes=16;
            Guid value;
            return CM_Get_DevNode_Property(node,ref property,out type,out value,ref bytes,0)==0 &&
                type==13 && bytes==16 ? value : Guid.Empty; // DEVPKEY_Device_ContainerId
        }
        private static string Property(uint node,uint key)
        {
            var buffer=new char[2048];
            uint type,bytes=(uint)buffer.Length*2;
            if (CM_Get_DevNode_Registry_Property(node,key,out type,buffer,ref bytes,0)!=0 ||
                (type!=1 && type!=7) || bytes<2) return null;
            return new string(buffer,0,(int)bytes/2).TrimEnd('\0');
        }
        internal static string CheckDevice(string id,string service,string compatible)
        {
            if (String.Equals(service,"USBSTOR",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(service,"UASPStor",StringComparison.OrdinalIgnoreCase)) return Drive;
            // Windows creates child nodes without a USB class for the RGB
            // lights on some receivers. Their real USB interfaces still count.
            if (String.IsNullOrEmpty(compatible))
                return id.IndexOf(@"&LAMPARRAY\",StringComparison.OrdinalIgnoreCase)>=0 ? null : Unknown;
            return compatible.Split('\0').Any(v=>v.StartsWith(@"USB\Class_08",StringComparison.OrdinalIgnoreCase)
                || v.StartsWith(@"USB\DevClass_08",StringComparison.OrdinalIgnoreCase)) ? Drive : null;
        }
        internal static bool OnHub(uint node,HashSet<uint> hubs,Func<uint,uint> parent)
        {
            for (int i=0;i<16 && node!=0;i++) {
                node=parent(node);
                if (hubs.Contains(node)) return true;
            }
            return false;
        }
        private static uint ParentNode(uint node)
        {
            uint parent;
            return CM_Get_Parent(out parent,node,0)==0 ? parent : 0;
        }
        internal static string StorageWarning()
        {
            string[] ids=Present();
            if (ids==null) return Unknown;
            var markers=ids.Where(id=>id.StartsWith(Marker,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (markers.Length!=1) return Unknown;
            uint hub=ParentOf(markers[0]);
            if (hub==0) return Unknown;
            // The marker and receivers are on USB 2. A drive can be on the
            // separate SuperSpeed hub in the same physical device container.
            Guid group=Container(hub);
            var hubs=new HashSet<uint>{hub};
            var nodes=new Dictionary<uint,string>();
            foreach (string id in ids) {
                if (!id.StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase)) continue;
                uint node;
                if (CM_Locate_DevNode(out node,id,0)!=0) return Unknown;
                if (id.StartsWith(@"USB\VID_0BDA&PID_0409\",StringComparison.OrdinalIgnoreCase)) {
                    Guid peer=Container(node);
                    if (group==Guid.Empty || peer==Guid.Empty || peer==group) hubs.Add(node);
                }
                nodes[node]=id;
            }
            string issue=null;
            foreach (uint node in nodes.Keys) {
                if (!OnHub(node,hubs,ParentNode)) continue;
                string warning=CheckDevice(nodes[node],Property(node,5),Property(node,3)); // Service and CompatibleIDs
                if (warning==Drive) return Drive;
                if (warning!=null) issue=warning;
            }
            return issue;
        }
        private static string Receiver(string[] ids,string prefix,uint hub)
        {
            bool found=false;
            foreach (string id in ids.Where(x=>x.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))) {
                found=true;
                uint node=ParentOf(id);
                for (int i=0;i<10 && node!=0;i++) {
                    if (node==hub) return "on AW39";
                    uint parent;
                    if (CM_Get_Parent(out parent,node,0)!=0) break;
                    node=parent;
                }
            }
            return found ? "elsewhere on PC" : "not seen";
        }
        internal static string Describe()
        {
            var ids=Present();
            if (ids==null) return "Windows could not read USB devices.";
            var marker=ids.Where(x=>x.StartsWith(Marker,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (marker.Length==0) return "Windows cannot see the AW39 hub. Check the Mac or the USB-B cable.";
            uint hub=marker.Length==1 ? ParentOf(marker[0]) : 0;
            if (hub==0) return "The monitor hub could not be identified unambiguously.";
            return "Windows sees the AW39 hub. Logitech G915 "+Receiver(ids,@"USB\VID_046D&PID_C547\",hub)+
                ". Razer Basilisk "+Receiver(ids,@"USB\VID_1532&PID_00B9\",hub)+". "+
                (StorageWarning()??"No USB storage detected on this hub.");
        }
    }
}
