using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AwSwitch
{
    // Only keep monitor model identifiers, display events and timestamps. Do not
    // retain device serials, full event messages, session addresses or window data.
    internal sealed class DisplayEvent
    {
        public readonly DateTime When;
        public readonly string Text;
        public readonly bool Warning;
        public DisplayEvent(DateTime when,string text,bool warning=false)
        {
            When=when; Text=text; Warning=warning;
        }
        public string Line { get { return When.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)+"  "+Text; } }
    }

    internal static class DisplayHistory
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Group; public uint Id; }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint node,string id,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        private static extern int CM_Get_DevNode_PropertyW(uint node,ref PropertyKey key,out uint type,out long value,ref uint bytes,uint flags);

        internal sealed class Detection
        {
            public DateTime When;
            public string Model;
            public bool Present;
        }
        private static IEnumerable<Detection> Arrivals(HashSet<string> ids)
        {
            var found=new List<Detection>();
            using(var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY")) {
                if (root==null) return found;
                foreach(string model in root.GetSubKeyNames().Where(n=>n.StartsWith("DEL",StringComparison.OrdinalIgnoreCase))) {
                    using (var monitors=root.OpenSubKey(model)) {
                        if (monitors==null) continue;
                        foreach(string device in monitors.GetSubKeyNames()) {
                            using(var config=monitors.OpenSubKey(device+@"\Device Parameters")) {
                                if (config==null || !WindowsDdc.IsTarget(config.GetValue("EDID") as byte[])) continue;
                            }
                            ids.Add(model);
                            uint node,type,bytes=8;
                            long time;
                            var key=new PropertyKey { Group=new Guid("83da6326-97a6-4088-9453-a1923f573b29"), Id=102 };
                            if (CM_Locate_DevNodeW(out node,@"DISPLAY\"+model+@"\"+device,1)!=0) continue;
                            if (CM_Get_DevNode_PropertyW(node,ref key,out type,out time,ref bytes,0)==0 &&
                                bytes==8 && type==16 && time>0)
                                found.Add(new Detection { When=DateTime.FromFileTime(time), Model=model, Present=true });
                        }
                    }
                }
            }
            return found;
        }

        internal static string Duration(TimeSpan span)
        {
            return span.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)+" s";
        }

        // A gap is a Windows device-record interval. It includes time intentionally
        // spent on another source and cannot tell us when the OLED actually lit up.
        internal static IEnumerable<DisplayEvent> Pair(IEnumerable<Detection> records)
        {
            Detection last=null;
            foreach(var d in records.OrderBy(x=>x.When)) {
                if (d.Present) {
                    var text="AW39 detected  ·  "+d.Model;
                    if (last!=null && d.When>=last.When && (d.When-last.When).TotalMinutes<=3)
                        text+="  ·  "+Duration(d.When-last.When)+" since removal";
                    yield return new DisplayEvent(d.When,text);
                    last=null;
                } else {
                    last=d;
                    yield return new DisplayEvent(d.When,"AW39 removed  ·  "+d.Model,true);
                }
            }
        }

        private static void Events(string name,string criteria,int limit,Action<EventRecord,DateTime> consume,int days=1)
        {
            string age=(86400000L*days).ToString(CultureInfo.InvariantCulture);
            var q=new EventLogQuery(name,PathType.LogName,"*[System[("+criteria+") and TimeCreated[timediff(@SystemTime) <= "+age+"]]]") { ReverseDirection=true };
            using(var reader=new EventLogReader(q)) {
                for(int i=0;i<limit;i++) {
                    using(var row=reader.ReadEvent()) {
                        if (row==null) break;
                        if (row.TimeCreated.HasValue) consume(row,row.TimeCreated.Value);
                    }
                }
            }
        }

        internal static string GraphicsWeek()
        {
            int failed=0,resets=0;
            try {
                Events("System","(Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or (Provider[@Name='nvlddmkm'] and EventID=153)",2000,(row,time)=>{
                    var fields=row.Properties;
                    if (row.Id==41 && fields.Count>0 && Convert.ToUInt32(fields[0].Value)==0x116) failed++;
                    if (row.Id==153 && fields.Count>1 && Convert.ToString(fields[1].Value).StartsWith("Reset TDR occurred",StringComparison.OrdinalIgnoreCase)) resets++;
                },7);
                return "Last 7 days  ·  "+failed+" graphics crash"+(failed==1?"":"es")+" (0x116)  ·  "+resets+" NVIDIA reset"+(resets==1?"":"s")+" logged";
            } catch(Exception) { return "Windows graphics history unavailable."; }
        }
        internal static List<DisplayEvent> Recent()
        {
            var now=DateTime.Now;
            var result=new List<DisplayEvent>();
            var detections=new List<Detection>();
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try {
                detections.AddRange(Arrivals(ids).Where(x=>x.When>now.AddDays(-1)));
            } catch(Exception) { result.Add(new DisplayEvent(now,"Windows arrival times unavailable.",true)); }
            try {
                Events("Microsoft-Windows-Kernel-PnP/Device Management","EventID=1010",600,(row,time)=>{
                    var values=row.Properties;
                    if (values.Count==0) return;
                    string[] parts=Convert.ToString(values[0].Value).Split('\\');
                    if (parts.Length>=2 && parts[0]=="DISPLAY" && ids.Contains(parts[1]))
                        detections.Add(new Detection { When=time, Model=parts[1] });
                });
            } catch(Exception) { result.Add(new DisplayEvent(now,"Windows monitor history unavailable.",true)); }
            result.AddRange(Pair(detections));
            try {
                Events("Application","(Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Dwminit'] and EventID=0)",100,(row,time)=>{
                    if (row.ProviderName=="Dwminit") result.Add(new DisplayEvent(time,"Desktop Window Manager exited",true));
                    else if (row.Properties.Count!=0 && String.Equals(row.Properties[0].Value as string,"dwm.exe",StringComparison.OrdinalIgnoreCase))
                        result.Add(new DisplayEvent(time,"Desktop Window Manager fault",true));
                });
            } catch(Exception) { result.Add(new DisplayEvent(now,"Windows desktop history unavailable.",true)); }
            try {
                DateTime? last=null;
                Events("System","(Provider[@Name='Display'] and EventID=4101) or (Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153))",150,(row,time)=>{
                    if (row.Id==4101) result.Add(new DisplayEvent(time,"Display driver recovered  ·  4101",true));
                    else if (last==null || (last.Value-time).TotalSeconds>3) {
                        result.Add(new DisplayEvent(time,"NVIDIA driver event  ·  "+row.Id,true));
                        last=time;
                    }
                });
            } catch(Exception) { result.Add(new DisplayEvent(now,"Display driver history unavailable.",true)); }
            return result.OrderByDescending(x=>x.When).Take(50).ToList();
        }
    }
}
