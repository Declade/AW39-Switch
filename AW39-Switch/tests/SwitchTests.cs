using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AwSwitch;
using System.Windows;
using Area=System.Drawing.Rectangle;

internal class EmulatedPanel : IPanel
{
    internal const string List = "(prot(monitor)model(AW3926QW)cmds(01 02 03)vcp(60( 1B 0F 11 12) E5 E7(00 01 FF) E8 E9(00 01 02 21 22 24 29 2A 31 32 34) EA(F3 F5 F800 F801))mccs_ver(2.1))";
    public bool Hub=true;
    public Features Supported { get; set; }
    public PanelState Current = new PanelState(0, 0x0F0F, 0x6F7B);
    public List<string> Calls = new List<string>();
    public Feature? Ignore, Throw, Interrupt;
    public int Blackout, ReadErrors;
    public bool ReplaceInputsOnSwitch;
    public int Elapsed;
    public EmulatedPanel() { Supported = new Features(List); }
    public PanelState Read()
    {
        if (ReadErrors > 0) { ReadErrors--; throw new InvalidOperationException("Reconnecting"); }
        return Current;
    }
    public void Write(Feature command, int value)
    {
        Supported.ValidateWrite(command, value);
        Calls.Add(String.Format("{0:X2} {1:X4}", (int)command, value));
        if (Interrupt==command) throw new DisplayInterrupted("Connection changed.");
        if (Throw == command) throw new InvalidOperationException("Rejected.");
        if (Ignore == command) return;
        var s = Current;
        if (command == Feature.Usb) Hub=!Hub;
        else if (command==Feature.Swap) {
            if (s.Mode.Count()!=2 || s.Mode.IsInset() || value!=0xF010) throw new Exception("Invalid video swap.");
            Current=new PanelState((int)s.Mode,(s.FirstRaw & ~255) | (int)s.Input(1),(s.Packed & ~31) | (int)s.Main);
        }
        else if (command == Feature.Layout)
            Current = new PanelState(value, s.FirstRaw, ReplaceInputsOnSwitch ? 0x4DF1 : s.Packed);
        else if (command == Feature.Main) {
            if (s.Mode == Layout.Single && (s.FirstRaw >> 8) != value) throw new Exception("Unsafe main change");
            Current = new PanelState((int)s.Mode, (s.FirstRaw & 0xFF00) | value, s.Packed);
        }
        else if (command == Feature.Others) {
            if ((value & 31)==(int)s.Main || (s.Mode.Count()==3 && ((value>>5)&31)==(int)s.Main)) return;
            if ((s.Packed & ~s.Mask) != (value & ~s.Mask)) throw new Exception("Changed unused bits.");
            Current = new PanelState((int)s.Mode, s.FirstRaw, value);
        } else throw new Exception("Invalid command.");
        ReadErrors = Blackout;
    }
    public void Pause(int ms) { Elapsed += ms; }
}

internal static class SwitchTests
{
    private static int checkedCount;
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
        checkedCount++;
    }
    private static void Refuses(Action act, string text)
    {
        try { act(); } catch (InvalidOperationException ex) { Check(ex.Message.Contains(text), ex.Message); return; }
        throw new Exception("Should refuse " + text);
    }
    private static void IdentityAndOptions()
    {
        var edid = new byte[128];
        edid[75] = 0xFC;
        Encoding.ASCII.GetBytes("AW3926QW\n    ").CopyTo(edid, 77);
        Check(WindowsDdc.IsTarget(edid), "model match");
        edid[80] = 49;
        Check(!WindowsDdc.IsTarget(edid) && !WindowsDdc.IsTarget(null) && !WindowsDdc.IsTarget(new byte[24]), "wrong monitor");
        string input = EmulatedPanel.List;
        Refuses(() => new Features(input.Replace("3926","3423")), "AW3926QW");
        Refuses(() => new Features(input.Replace(" E8 ", " ")), "window source");
        Refuses(() => new Features(input.Replace("E9(", "F9(")), "E9");
        Refuses(() => new Features(input.Replace("00 01","01")), "full-screen");
        var features = new Features(input);
        Refuses(() => features.ValidateWrite((Feature)0xD6, 5), "Unsupported");
        Refuses(() => features.ValidateWrite(Feature.Layout, 1), "not supported");
        Refuses(() => features.ValidateWrite(Feature.Main, 0x19), "not supported");
        Refuses(() => features.ValidateWrite(Feature.Others, 0xFFFF), "Unexpected");
        var defaults = Preferences.Defaults();
        var primary = defaults.Presets[0];
        Check(primary.Layout==Layout.StackRight && primary.Inputs[0]==Port.DisplayPort &&
            primary.Inputs[1]==Port.USBC && primary.Inputs[2]==Port.HDMI2 &&
            defaults.NameOf(primary.Inputs[1])=="Work Mac" && defaults.NameOf(primary.Inputs[2])=="Private Mac" &&
            primary.Layout.Positions()[2]=="Bottom right","work Mac on USB-C, private Mac on HDMI 2");
        var p = Preferences.Defaults().Presets[1];
        Check(p.Layout == Layout.StackRight && p.Inputs.SequenceEqual(new [] { Port.DisplayPort, Port.USBC, Port.HDMI1 }), "factory preset");
        Check(p.Layout.Positions().SequenceEqual(new [] { "Left", "Top right", "Bottom right" }), "slot order");
        p.Confirmed = true;
        p.Assign(1, Port.HDMI1);
        Check(p.Inputs[2] == Port.USBC && p.Inputs[1] == Port.HDMI1 && !p.Confirmed, "swap");
        p.Assign(1, Port.HDMI2);
        Check(p.Inputs[1] == Port.HDMI2 && p.Inputs[2] == Port.USBC, "replace");
        p.Inputs[1] = Port.USBC;
        Refuses(p.Validate, "different ports");
    }
    private static void Requested()
    {
        Port pc = Port.DisplayPort;
        var panel = new EmulatedPanel();
        var original = panel.Current;
        var app = new SwitchEngine(panel);
        var p = Preferences.Defaults().Presets[1];
        Check(app.Status().Main == pc && panel.Calls.Count == 0, "read-only detection");
        var trial = app.Apply(p, pc, false);
        Check(trial.Changed && panel.Calls.SequenceEqual(new [] { "E9 0031", "E8 6E3B" }), "desired writes only");
        Check(trial.After.Input(1) == Port.USBC && trial.After.Input(2) == Port.HDMI1, "sources");
        Check(!app.Apply(p, pc, false).Changed && panel.Calls.Count == 2, "idempotent");
        var undo = app.Undo(trial, pc);
        Check(undo.After.Matches(original) && panel.Calls.Last() == "E9 0000", "rollback to desktop");
        Check(!app.Undo(trial, pc).Changed, "repeat undo");
        app.Apply(p, pc, true);
        app.Apply(p, pc, true);
        Check(panel.Current.Matches(original), "toggle to full screen");
        Check(!app.Full(pc).Changed && panel.Calls.All(w => !w.StartsWith("60")), "never switch PC input");
        var second = app.Apply(Preferences.Defaults().Presets[0],pc,true);
        Check(second.After.Packed == 0x6E5B && second.After.Input(1)==Port.USBC && second.After.Input(2)==Port.HDMI2, "HDMI 2 variant");
        app.Full(pc);
        var other = app.Apply(Preferences.Defaults().Presets[2], pc, true);
        var changed = app.Apply(p, pc, true);
        Check(app.Undo(changed, pc).After.Matches(other.After), "restore different split");
        app.Full(pc);
        app.Apply(Preferences.Defaults().Presets[3], pc, true);
        Refuses(() => app.Undo(trial, pc), "elsewhere");
        Check(panel.Current.Mode == Layout.SmallInset, "external change wins");
        panel.Current=new PanelState(0,0x0F12,0x6E5B);
        Check(app.Status().Main==Port.HDMI2 && app.Full(pc).After.Main==pc, "DP return from full-screen HDMI 2");
        panel.Current=new PanelState(0,0x0012,0x6E5B);
        Refuses(()=>app.Full(pc),"did not identify");
        panel.Current=new PanelState(0,0x0F12,0x6E5B);
        var fromHdmi=app.Apply(Preferences.Defaults().Presets[0],pc,false);
        Check(fromHdmi.After.Main==pc && app.Undo(fromHdmi,pc).After.Main==Port.HDMI2, "undo split begun on HDMI 2");
    }
    private static void Faults()
    {
        Port pc = Port.DisplayPort;
        var p = Preferences.Defaults().Presets[1];
        var panel = new EmulatedPanel { Blackout = 3, ReplaceInputsOnSwitch = true };
        var app = new SwitchEngine(panel);
        var trial = app.Apply(p, pc, false);
        Check(panel.Current.Packed == ((0x4DF1 & ~1023) | 0x23B), "read-modify-write after resync");
        Check(panel.Elapsed > 1300 && trial.After.AsProfile("copied").SameSplit(p), "wait for display");
        foreach (bool ignore in new [] { true, false }) {
            panel = new EmulatedPanel();
            if (ignore) panel.Ignore = Feature.Others; else panel.Throw = Feature.Others;
            app = new SwitchEngine(panel);
            Refuses(() => app.Apply(p, pc, false), "previous view is back");
            Check(panel.Current.Mode == Layout.Single && panel.Current.Main == pc, "recover from partial write");
        }
        panel = new EmulatedPanel { Ignore = Feature.Layout };
        app = new SwitchEngine(panel);
        Refuses(() => app.Apply(p, pc, false), "Could not verify");
        Check(panel.Calls.Count == 1, "ignored layout cannot send input changes");
        panel = new EmulatedPanel { Supported = new Features(EmulatedPanel.List.Replace(" 31 ", " ")) };
        app = new SwitchEngine(panel);
        Refuses(() => app.Apply(p, pc, false), "requested layout");
        panel.Supported = new Features(EmulatedPanel.List.Replace(" 11 ", " "));
        Refuses(() => app.Apply(p, pc, false), "one of these inputs");
        panel.Supported = new Features(EmulatedPanel.List);
        var noPc = p.Copy(); noPc.Assign(0,Port.HDMI2);
        Refuses(() => app.Apply(noPc, pc, false), "Keep DisplayPort");
        Check(panel.Calls.Count == 0, "preflight before all writes");
        panel.ReadErrors = 1;
        Refuses(() => app.Apply(p, pc, false), "Reconnecting");
        Check(panel.Calls.Count == 0, "unreadable monitor");
    }
    private static void WorkMac()
    {
        var pc=Port.DisplayPort;
        foreach (var layout in new[]{Layout.Halves,Layout.WideLeft,Layout.WideRight}) {
            var m=new EmulatedPanel{Current=new PanelState(0,0x0F0F,0x6E52)};
            var s=new SwitchEngine(m);
            var right=new Profile("Work Mac",layout,Port.USBC,pc,Port.HDMI2);
            var trial=s.Apply(right,pc,false);
            Check(trial.After.Main==Port.USBC && trial.After.Input(1)==pc &&
                m.Calls.SequenceEqual(new[]{"E9 00"+((int)layout).ToString("X2"),"E8 6E5B","E5 F010"}),"Mac left with stale HDMI 2");
            Check(m.Elapsed>=8000,"fresh USB-C pair settles before swap");
            Check(s.Undo(trial,pc).After.Matches(trial.Before) && m.Calls.Skip(3).SequenceEqual(new[]{"E5 F010","E9 0000"}),"swap Windows back before closing");
            var left=new Profile("Work Mac",layout,pc,Port.USBC,Port.HDMI2);
            m.Calls.Clear();
            s.Apply(left,pc,false);
            Check(m.Calls.Count==1 && m.Current.Input(1)==Port.USBC,"Windows left, remembered USB-C");
            s.Apply(right,pc,false);
            Check(m.Calls.Last()=="E5 F010","already showing both inputs");
            s.Apply(left,pc,false);
            Check(m.Calls.Count==3 && m.Current.Main==pc,"single swap for the reverse order");
            m.Ignore=Feature.Swap;
            Refuses(()=>s.Apply(right,pc,false),"previous view is back");
            Check(m.Calls.Count==4 && m.Current.Main==pc,"no second toggle after ignored swap");
        }
        var m2=new EmulatedPanel{Current=new PanelState(0,0x0F0F,0x6E52)};
        var engine=new SwitchEngine(m2);
        var inset=engine.Apply(new Profile("Inset",Layout.SmallInset,pc,Port.USBC,Port.HDMI2),pc,false);
        Check(inset.After.Input(1)==Port.USBC && m2.Calls.SequenceEqual(new[]{"E9 0021","E8 6E5B"}),"USB-C inset with stale HDMI 2");
        Refuses(()=>m2.Supported.ValidateWrite(Feature.Swap,0xF000),"Video Swap");
        Refuses(()=>new Features(EmulatedPanel.List.Replace(" E5 "," ")).ValidateWrite(Feature.Swap,0xF010),"Video Swap");
    }

    private static void AllLayouts()
    {
        // Test all input permutations, including moving the PC into a secondary pane.
        foreach (Layout mode in Layouts.Choices)
        foreach (Port a in Layouts.Ports)
        foreach (Port b in Layouts.Ports.Where(x => x != a))
        foreach (Port c in Layouts.Ports.Where(x => x != a && x != b)) {
            var profile = new Profile("Test", mode, a, b, c);
            var expected = PanelState.For(profile, 0x6F7B);
            Check(expected.AsProfile("Copy").SameSplit(profile), "mapping round trip " + mode);
            if (!expected.Includes(Port.DisplayPort)) continue;
            var panel = new EmulatedPanel();
            var app = new SwitchEngine(panel);
            var trial = app.Apply(profile, Port.DisplayPort, false);
            Check(trial.After.Matches(expected), "apply permutation " + mode);
            Check(app.Undo(trial, Port.DisplayPort).After.Matches(trial.Before), "undo permutation " + mode);
        }
    }
    internal static VideoSample Sample(bool aw,bool secondary,string id="DELA2F9")
    {
        var paths=new List<VideoPath>();
        if (aw) paths.Add(new VideoPath { Model="AW3926QW", Available=true, Connection="DisplayPort", Identifier=id,
            Width=id=="DELA2F9"?5120U:2560U, Height=2160, Hz=165, Bits=10, Color="HDR" });
        if (secondary) paths.Add(new VideoPath { Model="ROG PG278QR", Available=true, Connection="DisplayPort", Identifier="AUS27B1",
            Width=2560, Height=1440, Hz=59.95, Bits=8, Color="SDR" });
        return new VideoSample(paths);
    }

    private static void Reconnect()
    {
        int ms=0,reads=0;
        var guard=new ReconnectGuard(()=>{
            reads++;
            if(ms<400) return Sample(true,true);
            if(ms<12400) return Sample(false,true);
            return Sample(true,ms>=13000,"DELA2FB");
        },()=>ms,delay=>ms+=delay);
        Check(guard.WaitStable()==0 && reads==0,"no continuous polling");
        guard.Changed();
        Check(guard.WaitStable()==guard.Revision && ms==13800,"wait through twelve seconds and secondary change");
        int last=reads;
        guard.WaitStable();
        Check(last==reads,"no extra polling after reconnect");
        ms=0;
        guard=new ReconnectGuard(()=>Sample(true,true),()=>ms,delay=>{ms+=delay;if(ms==600)guard.Changed();});
        guard.Changed();
        Check(guard.WaitStable()==2 && ms==1400,"display event restarts stability period");
        ms=0;
        guard=new ReconnectGuard(()=>{if(ms==400)ms+=11700;return Sample(true,true);},()=>ms,delay=>ms+=delay);
        guard.Changed();
        guard.WaitStable();
        Check(ms==12900,"slow Windows call does not count as stable");
        ms=0;
        guard=new ReconnectGuard(()=>Sample(false,true),()=>ms,delay=>ms+=delay);
        guard.Changed();
        Refuses(()=>guard.WaitStable(),"could not confirm");
        Check(ms==24000,"bounded timeout");
        var two=Sample(true,true);
        two.Paths.Add(Sample(true,false).Monitor);
        guard=new ReconnectGuard(()=>two,()=>ms,delay=>ms+=delay);
        guard.Changed();
        Refuses(()=>guard.WaitStable(),"More than one");
        var panel=new EmulatedPanel { Blackout=22 };
        var profile=Preferences.ThreeSources();
        var change=new SwitchEngine(panel).Apply(profile,Port.DisplayPort,false);
        Check(change.After.Matches(PanelState.For(profile,0)) && panel.Calls.Count==2,"long DDC silence with no repeated commands");
        panel=new EmulatedPanel { Blackout=200 };
        Refuses(()=>new SwitchEngine(panel).Apply(profile,Port.DisplayPort,false),"did not reconnect");
        Check(panel.Calls.SequenceEqual(new[]{"E9 0031"}),"no second command or rollback after lost connection");
        panel=new EmulatedPanel { Interrupt=Feature.Others };
        Refuses(()=>new SwitchEngine(panel).Apply(profile,Port.DisplayPort,false),"Connection changed");
        Check(panel.Calls.Count==2 && panel.Current.Mode==Layout.StackRight,"do not roll back a changed display path");
        panel=new EmulatedPanel { Current=new PanelState(0x31,0x0F0F,0x6E3B) };
        new SwitchEngine(panel).Apply(Preferences.ThreeSources(),Port.DisplayPort,true);
        Check(panel.Calls.SequenceEqual(new[]{"E8 6E5B"}),"change right sources without changing the layout or Windows main input");
        var t=new LinkTimeline();
        var at=new DateTime(2026,1,1,10,30,0);
        Check(t.Observe(Sample(true,true),TimeSpan.Zero,at),"record initial signals");
        Check(!t.Observe(Sample(true,true),TimeSpan.FromSeconds(.3),at.AddSeconds(.3)),"deduplicate normal readings");
        for(int i=1;i<=12;i++) t.Observe(Sample(false,true),TimeSpan.FromSeconds(i),at.AddSeconds(i));
        t.Observe(Sample(true,true),TimeSpan.FromSeconds(13),at.AddSeconds(13));
        Check(t.Entries.Count==4 && t.Entries.First().Text.Contains("absent for 12.0 s"),"isolated AW39 disconnect");
        t.Observe(Sample(false,false),TimeSpan.FromSeconds(14),at.AddSeconds(14));
        Check(t.Entries.First().Text.Contains("No other"),"both displays disappear");
        t.Observe(Sample(true,true),TimeSpan.FromSeconds(23),at.AddSeconds(23));
        Check(t.Entries.Any(e=>e.Text.Contains("Sampling paused for 9.0 s")) && !t.Entries.Any(e=>e.Text.Contains("absent for 9.0 s")),"do not count a stalled query as an outage");
        t.Observe(new VideoSample(new List<VideoPath>(),"No session"),TimeSpan.FromSeconds(24),at.AddSeconds(24));
        t.Observe(Sample(true,true),TimeSpan.FromSeconds(25),at.AddSeconds(25));
        Check(t.Entries.Any(e=>e.Text=="No session") && t.Entries.Any(e=>e.Text.Contains("paths available again")),"handle session loss");
        for(int j=0;j<180;j++) t.Add(at,"event");
        Check(t.Entries.Count==150,"bounded watch history");
        var events=DisplayHistory.Pair(new [] {
            new DisplayHistory.Detection { When=at.AddSeconds(12.104), Model="DELA2F9", Present=true },
            new DisplayHistory.Detection { When=at, Model="DELA2FB" },
            new DisplayHistory.Detection { When=at.AddMinutes(1), Model="DELA2F9" },
            new DisplayHistory.Detection { When=at.AddMinutes(8), Model="DELA2FB", Present=true }
        }).ToList();
        Check(events.Count==4 && events[1].Text.Contains("12.1 s") && !events[3].Text.Contains("since removal"),"short Windows gaps only");
        string report=DisplayCheck.Report(Sample(true,true),"7 days",events,new DisplayEvent[0]);
        Check(report.Contains("5120x2160 @ 165 Hz 10-bit HDR") && report.Contains("12.1 s") && !report.Contains(@"DISPLAY\"),"text report excludes instance paths");
    }
    private static void SaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), "Aw39-test-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(path);
        try {
            var prefs = store.Load();
            prefs.Presets[0].Name = "Work + gaming";
            prefs.Names[1] = "Mac";
            store.Save(prefs);
            prefs.Presets[0].Confirmed = true;
            prefs.Selected = 3;
            store.Save(prefs);
            var saved = store.Load();
            Check(saved.Presets[0].Confirmed && saved.Selected == 3 && saved.Names[1] == "Mac" && saved.Presets[0].Name == "Work + gaming", "stored settings");
            prefs.Presets[0].Inputs[0] = (Port)999;
            Refuses(() => store.Save(prefs), "different ports");
            Check(store.Load().Presets[0].Inputs[0] == Port.DisplayPort, "preserve good file");
        } finally {
            if (File.Exists(store.Path)) File.Delete(store.Path);
            if (Directory.Exists(path)) Directory.Delete(path, false);
        }
    }
    private static void UsbSwitch()
    {
        int reads=0,waited=0;
        var good=WindowsDdc.ReadReply(()=>{
            if (++reads<3) throw new WindowsDdc.DdcFailure("read",0xC0262589);
            return 0x1500;
        },ms=>waited+=ms);
        Check(good==0x1500 && reads==3 && waited==540,"malformed DDC packet read recovery");
        reads=0;
        Refuses(()=>WindowsDdc.ReadReply<int>(delegate { reads++; throw new WindowsDdc.DdcFailure("read",0xC026258B); },ms=>{}),"0xC026258B");
        Check(reads==3,"GET retry limit");
        reads=0;
        Refuses(()=>WindowsDdc.ReadReply<int>(delegate { reads++; throw new WindowsDdc.DdcFailure("read",0xC0262584); },ms=>{}),"0xC0262584");
        Check(reads==1,"unsupported feature fails immediately");
        var m=new EmulatedPanel();
        Func<bool?> probe=()=>m.Hub;
        foreach (var s in new [] {m.Current, new PanelState(0x24,0x0F0F,0x12),
            new PanelState(0x24,0x120F,0x1B),new PanelState(0x31,0x0F0F,0x1B),
            new PanelState(0x31,0x0F0F,0x1B|(0x1B<<5))}) {
            m.Current=s;
            Check(!UsbHandoff.Run(m,probe).Verified && m.Calls.Count==0,"unsafe USB setup");
        }
        m.Current=new PanelState(0x31,0x0F0F,0x1B|(0x12<<5));
        foreach (string missing in new [] {"", "E7(00 01)", "E7(00 01 FFFF)"}) {
            m.Supported=new Features(EmulatedPanel.List.Replace("E7(00 01 FF)",missing));
            Check(!UsbHandoff.Run(m,probe).Verified && m.Calls.Count==0,"no advertised USB switch");
            Refuses(()=>m.Supported.ValidateWrite(Feature.Usb,0xFF00),"USB Switch");
        }
        m.Supported=new Features(EmulatedPanel.List);
        var hubs=new HashSet<uint>{2,3};
        uint[] parents={0,0,1,1,2,3,5,1};
        Func<uint,uint> parent=n=>parents[n];
        Check(WindowsHub.OnHub(4,hubs,parent) && WindowsHub.OnHub(5,hubs,parent) &&
            WindowsHub.OnHub(6,hubs,parent) && !WindowsHub.OnHub(7,hubs,parent),
            "USB 2, SuperSpeed and nested monitor ports exclude a directly connected disk");
        Check(WindowsHub.CheckDevice("disk","UASPStor",null)==WindowsHub.Drive &&
            WindowsHub.CheckDevice("disk","usbstor",null)==WindowsHub.Drive &&
            WindowsHub.CheckDevice("composite","other","USB\\Class_03\0USB\\Class_08&SubClass_06&Prot_50")==WindowsHub.Drive &&
            WindowsHub.CheckDevice("adapter",null,@"USB\DevClass_08")==WindowsHub.Drive,"mass storage driver and interface detection");
        Check(WindowsHub.CheckDevice("mouse","HidUsb",@"USB\Class_03")==null &&
            WindowsHub.CheckDevice(@"USB\VID_1234&PID_1234&LAMPARRAY\0",null,"")==null &&
            WindowsHub.CheckDevice("unknown",null,"")==WindowsHub.Unknown,"lighting child nodes, HID and incomplete storage check");
        foreach (string warning in new[]{WindowsHub.Drive,WindowsHub.Unknown}) {
            foreach (bool automatic in new[]{false,true}) {
                bool sent=false;
                var res=UsbHandoff.Run(m,probe,automatic?m.Current:null,()=>true,()=>sent=true,()=>warning);
                Check(res.Cancelled && res.BlockedByStorage && !res.Verified && res.Message==warning &&
                    !sent && m.Calls.Count==0 && m.Hub && res.State.Matches(m.Current),"no write or outgoing notice with storage");
            }
        }
        int samples=0;
        Check(UsbHandoff.Run(m,()=>++samples==1,m.Current,()=>true,null,()=>null).Cancelled &&
            m.Calls.Count==0,"hub ownership changed during storage scan");
        int edgeChecks=0;
        Check(UsbHandoff.Run(m,probe,m.Current,()=>++edgeChecks==1,null,()=>null).Cancelled &&
            m.Calls.Count==0,"pointer moved back during storage scan");
        foreach (var invalid in new[]{0,1,255,0x1500,0xFF01,0xFF02,0xFF04,0x1FF00})
            Refuses(()=>m.Supported.ValidateWrite(Feature.Usb,invalid),"USB Switch");
        foreach (Layout mode in Layouts.Choices) {
            foreach (bool reversed in new[]{false,true}) {
                var s=new PanelState((int)mode,reversed?0x0F1B:0x0F0F,(reversed?15:27)|(18<<5));
                m.Current=s;
                foreach (bool previous in new[]{true,false}) {
                    m.Calls.Clear();
                    var res=UsbHandoff.Run(m,probe);
                    Check(res.Verified && m.Hub!=previous && s.Matches(res.State) &&
                        m.Calls.SequenceEqual(new[]{"E7 FF00"}),"USB only, one switch per press");
                }
            }
        }
        foreach (int lag in new[]{0,2750,5740,8500,9875,10250}) {
            foreach (bool wasHere in new[]{true,false}) {
                var saved=new PanelState(0x24,0x0F1B,0x6E4F);
                m=new EmulatedPanel{Current=saved,Hub=wasHere};
                var result=UsbHandoff.Run(m,()=>m.Elapsed<lag ? wasHere : m.Hub,wasHere?saved:null,()=>true);
                Check(result.Verified==(lag<=9875) && m.Elapsed<=10000 && m.Calls.SequenceEqual(new[]{"E7 FF00"}) &&
                    saved.Matches(result.State),"delayed PnP state, no extra commands");
                if (lag==0) Check(m.Elapsed==250,"fast USB switch finishes without waiting for timeout");
            }
        }
        foreach (var kind in new[]{"ignored","failed","lost","unavailable","other controller","glitch"}) {
            m=new EmulatedPanel{Current=new PanelState(0x24,0x0F0F,0x1B)};
            if (kind=="ignored") m.Ignore=Feature.Usb;
            if (kind=="failed") m.Throw=Feature.Usb;
            if (kind=="lost") m.Blackout=1;
            int seen=0;
            var res=UsbHandoff.Run(m,delegate {
                seen++;
                if (kind=="other controller" && seen==2) m.Current=new PanelState(0,0x0F0F,0x1B);
                if (kind=="unavailable") return (bool?)null;
                if (kind=="glitch") return seen!=2;
                return m.Hub;
            });
            Check(!res.Verified && m.Calls.SequenceEqual(new[]{"E7 FF00"}),"no USB retry or video rollback for "+kind);
        }
    }
    private static void FollowMouse()
    {
        var pc=Port.DisplayPort;var mac=Port.USBC;
        var box=new Area(1440,0,2560,2160);
        var pair=new PanelState(0x24,0x0F1B,0x6E4F);
        var edge=PointerEdge.For(pair,Area.Empty);
        var normal=PointerEdge.For(new PanelState(0x24,0x0F0F,0x6E5B),Area.Empty);
        var center=new System.Drawing.Point(1800,1020);
        var enter=new System.Drawing.Point(1441,1020);
        var asus=new System.Drawing.Point(1411,1020);
        Check(edge.Side==BorderSide.Left && normal.Side==BorderSide.Right,"both two-pane orders");
        Check(edge.AtBorder(enter,box) && edge.AtBorder(asus,box) && !normal.AtBorder(enter,box),"ASUS neighbor crossing");
        foreach (var y in new[]{0,110,2110,2160,2450}) Check(!edge.AtBorder(new System.Drawing.Point(1440,y),box),"ASUS pass-through");
        var watch=new Crossing();
        Check(!watch.Sample(edge,box,enter,0,false) && !watch.Sample(edge,box,enter,200,false),"starting on seam is inert");
        Check(!watch.Sample(edge,box,center,250,false) && watch.Sample(edge,box,enter,300,false)
            && !watch.Sample(edge,box,asus,450,false),"start live check at divider without extra dwell");
        Check(edge.MaySend(new System.Drawing.Point(4,1100),box,250,false) &&
            !edge.MaySend(center,box,250,false) && !edge.MaySend(asus,box,250,true) &&
            !edge.MaySend(asus,box,1500,false),"continued crossing, reversal, drag and timeout");
        for(int t=480;t<3100;t+=25) Check(!watch.Sample(edge,box,enter,t,false),"no repeat while resting on seam");
        foreach (bool drag in new[]{true,false}) {
            watch=new Crossing();
            watch.Sample(edge,box,center,0,false);
            Check(watch.Sample(edge,box,enter,20,drag)==!drag,"skip a drag before starting the monitor check");
            Check(!edge.MaySend(drag?enter:center,box,230,drag),"cancel when dragging or backing away");
        }
        foreach (int side in new[]{0,1}) foreach (int interval in new[]{8,15,20,34,90}) {
            var path=side==0?edge:normal;
            int sign=side==0?-1:1,divider=side==0?box.Left:box.Right-1;
            foreach (int speed in new[]{100,750,2500,4800,9000,20000}) {
                var test=new Crossing();
                int actions=0,started=-1;
                for(int t=0;t<=10000;t+=interval) {
                    int offset=Math.Min(1439,(int)(t*speed/1000.0)-500);
                    var q=new System.Drawing.Point(divider+sign*offset,1080);
                    if(test.Sample(path,box,q,t,false)) {actions++;started=t;}
                }
                Check(actions==1 && started<=500000/speed+interval,"exactly one crossing at varying speeds");
                Check(path.MaySend(new System.Drawing.Point(divider+sign*1439,1080),box,250,false),
                    "no arbitrary cutoff in the adjacent screen");
            }
        }
        var diagonal=new System.Drawing.Point(10,800);
        Check(!edge.CrossedFrom(new System.Drawing.Point(1445,15),diagonal,box),"diagonal actually passed through a corner");
        watch=new Crossing();
        Check(!watch.Sample(edge,box,center,0,false) &&
            !watch.Sample(edge,box,new System.Drawing.Point(1439,30),20,false) &&
            !watch.Sample(edge,box,asus,50,false) && !watch.Sample(edge,box,enter,80,false),
            "enter via top bypass and remain on ASUS");
        watch=new Crossing();
        Check(!watch.Sample(edge,box,center,0,false) && !watch.Sample(edge,box,asus,800,false),
            "late tick after a suspended desktop cannot initiate transfer");
        watch=new Crossing();
        Check(!watch.Sample(edge,box,edge.Landing(box),0,false) && watch.Sample(edge,box,asus,25,false),
            "simple reverse trip from the new landing position");
        watch=new Crossing();
        watch.Reset(0,1500);
        for(int t=0;t<1500;t+=50) Check(!watch.Sample(edge,box,t%400==0?center:enter,t,false),"settle after USB arrival");
        var rightStack=PointerEdge.For(PanelState.For(Preferences.ThreeSources(),0),Area.Empty);
        Check(rightStack.Side==BorderSide.Right && rightStack.AtBorder(new System.Drawing.Point(3999,500),box)
            && !rightStack.AtBorder(new System.Drawing.Point(3999,1640),box),"ignore private HDMI pane");
        var cols=PanelState.For(new Profile("Columns",Layout.Columns,pc,Port.HDMI2,mac),0);
        Check(PointerEdge.For(cols,Area.Empty)==null && PointerEdge.For(PanelState.Full(pc,0),Area.Empty)==null,"no crossing through other desktops");
        var inset=PanelState.For(new Profile("Inset",Layout.SmallInset,pc,mac,Port.HDMI1),0);
        var mark=new[]{2560,2160,1600,1300,800,600};
        var region=Editor.SavedInset(mark,box);
        var pip=PointerEdge.For(inset,region);
        Check(region.Left==3040 && pip.Side==BorderSide.Inset && pip.AtBorder(new System.Drawing.Point(3400,1599),box)
            && !pip.AtBorder(pip.Landing(box),box),"calibrated PIP and return");
        watch=new Crossing();
        Check(!watch.Sample(pip,box,center,0,false) &&
            watch.Sample(pip,box,new System.Drawing.Point(3400,1599),15,false) &&
            !pip.MaySend(center,box,245,false),"leave the inset before transmission to cancel");
        Check(PointerEdge.For(inset,Area.Empty)==null && Editor.SavedInset(mark,new Area(0,0,5120,2160)).IsEmpty
            && Editor.SavedInset(new[]{2560,2160,int.MaxValue,2,300,150},box).IsEmpty,"stale or invalid mark disabled");
        foreach (Layout mode in Layouts.Choices)
        foreach (Port a in Layouts.Ports)
        foreach (Port b in Layouts.Ports.Where(x=>x!=a))
        foreach (Port c in Layouts.Ports.Where(x=>x!=a && x!=b)) {
            var state=PanelState.For(new Profile("Any",mode,a,b,c),0);
            var path=PointerEdge.For(state,region);
            if(path==null) continue;
            Check(state.Includes(pc) && state.Includes(mac) && box.Contains(path.Landing(box)) &&
                !path.AtBorder(path.Landing(box),box),"landing never triggers a return");
        }
        var m=new EmulatedPanel{Current=pair};
        m.ReadErrors=1;
        var transient=UsbHandoff.Run(m,()=>true,pair,()=>true);
        Check(transient.Cancelled && transient.State==null && !m.Calls.Any(),"lost preflight read does not send USB or permanently disable following");
        Check(UsbHandoff.Run(m,()=>false,pair,()=>true).Cancelled && !m.Calls.Any(),"hub not on Windows");
        Check(UsbHandoff.Run(m,()=>true,pair,()=>false).Cancelled && !m.Calls.Any(),"left divider during preflight");
        Check(UsbHandoff.Run(m,()=>true,new PanelState(0x24,0x0F0F,0x6E5B),()=>true).Cancelled && !m.Calls.Any(),"order changed during preflight");
        Check(UsbHandoff.Run(m,()=>m.Hub,pair,()=>true).Verified && m.Calls.SequenceEqual(new[]{"E7 FF00"}),"one USB action on owned crossing");
        Check(UsbHandoff.Run(m,()=>m.Hub,pair,()=>true).Cancelled && m.Calls.Count==1,"cannot pull hub back on a stale pointer");
    }

    private static void Placement()
    {
        var pc=new Area(1440,0,2560,2160);
        var center=DisplayRegion.Map(pc,new Int32Rect(480,630,1600,900),2560,2160);
        Check(center==new Area(1920,630,1600,900),"map crop to split screen");
        var output=DisplayRegion.Place(new Area(1440,0,2560,2088),center,144);
        Check(!output.IsEmpty && !output.IntersectsWith(center) && output.Width>=900,"split has room above or below");
        var rotated=new Area(-1440,-400,1440,2560);
        Check(DisplayRegion.Map(rotated,new Int32Rect(0,0,720,1280),720,1280)==rotated,"negative scaled origin");
        var random=new Random(399);
        foreach (var work in new[]{pc,rotated,new Area(-5120,0,5120,2160),new Area(0,0,1920,1080)})
        foreach (int dpi in new[]{96,120,144,192}) {
            Check(DisplayRegion.Place(work,work,dpi).IsEmpty,"no overlap when the entire display is selected");
            Check(!DisplayRegion.Place(work,Area.Empty,dpi).IsEmpty,"no restrictions for isolated output");
            for (int j=0;j<500;j++) {
                var r=new Area(work.X+random.Next(work.Width),work.Y+random.Next(work.Height),random.Next(1,work.Width),random.Next(1,work.Height));
                var result=DisplayRegion.Place(work,r,dpi);
                Check(result.IsEmpty || (work.Contains(result) && !result.IntersectsWith(r)),"output outside selected area");
            }
        }
    }

    [STAThread] public static void Main()
    {
        IdentityAndOptions(); Requested(); Faults(); WorkMac(); AllLayouts(); Reconnect(); SaveAndLoad(); Placement(); UsbSwitch(); FollowMouse();
        Console.WriteLine("Passed {0} checks. All writes used the simulated panel.", checkedCount);
    }
}
