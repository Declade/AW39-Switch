using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace AwSwitch
{
    internal sealed class VideoSample
    {
        public readonly List<VideoPath> Paths;
        public readonly string Error;
        public VideoSample(List<VideoPath> paths,string error=null) { Paths=paths; Error=error; }
        public static VideoSample Read()
        {
            try { return new VideoSample(VideoPath.Active()); }
            catch(Exception e) { return new VideoSample(new List<VideoPath>(),e is InvalidOperationException ? e.Message : "Display paths unavailable."); }
        }
        public VideoPath Monitor { get { return Paths.FirstOrDefault(x=>x.IsAW39 && x.Available); } }
        public string Others { get {
            var others=Paths.Where(x=>!x.IsAW39).Select(x=>x.Summary()).OrderBy(x=>x).ToArray();
            return others.Length==0 ? "No other active display detected" : String.Join("  /  ",others);
        } }
        public string[] Lines()
        {
            if (Error!=null) return new[]{Error};
            if (Paths.Count==0) return new[]{"Windows reports no active displays."};
            return Paths.Select(x=>x.Summary()).ToArray();
        }
    }

    // Only samples made during an explicit watch are compared. Absence and
    // unavailability of the Windows API are different observations.
    internal sealed class LinkTimeline
    {
        private string previousAw,previousOthers,previousError;
        private TimeSpan? missing,previousTick;
        public readonly List<DisplayEvent> Entries=new List<DisplayEvent>();
        public void Add(DateTime time,string message,bool warning=false)
        {
            Entries.Insert(0,new DisplayEvent(time,message,warning));
            if (Entries.Count>150) Entries.RemoveAt(Entries.Count-1);
        }
        public bool Observe(VideoSample sample,TimeSpan tick,DateTime now)
        {
            bool changed=false;
            if (previousTick.HasValue && (tick-previousTick.Value).TotalSeconds>1.5) {
                Add(now,"Sampling paused for "+DisplayHistory.Duration(tick-previousTick.Value),true);
                missing=null;
                changed=true;
            }
            previousTick=tick;
            if (sample.Error!=null) {
                missing=null;
                if (previousError==sample.Error) return changed;
                previousError=sample.Error;
                Add(now,sample.Error,true);
                return true;
            }
            if (previousError!=null) {
                Add(now,"Windows display paths available again");
                previousError=null;
                previousAw=null; previousOthers=null;
            }
            var aw=sample.Monitor;
            string current=aw!=null ? aw.Summary() : "";
            if (previousAw!=current) {
                if (aw==null) {
                    if (previousAw!=null) missing=tick;
                    Add(now,"AW39 absent from active Windows displays",true);
                } else {
                    string delay=missing.HasValue ? "  ·  absent for "+DisplayHistory.Duration(tick-missing.Value) : "";
                    Add(now,current+delay);
                    missing=null;
                }
                previousAw=current;
                changed=true;
            }
            if (previousOthers!=sample.Others) {
                previousOthers=sample.Others;
                Add(now,previousOthers,!sample.Paths.Any(x=>!x.IsAW39 && x.Available));
                changed=true;
            }
            return changed;
        }
    }

    internal sealed class DisplayCheck
    {
        internal readonly Window Window;
        private readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(400) };
        private readonly Stopwatch elapsed=new Stopwatch();
        private LinkTimeline watch=new LinkTimeline();
        private List<DisplayEvent> history=new List<DisplayEvent>();
        private VideoSample current;
        private string summary="";
        private bool closed,reading;
        private int generation;
        private static readonly Brush Normal=BrushOf("#D3DFEC"),Amber=BrushOf("#FFD29E"),Green=BrushOf("#77E4D1"),Muted=BrushOf("#A8B5C5");
        private const string Tip="A gap can include time spent on another input. Windows saves the last arrival per monitor identity. It cannot tell when the picture becomes visible.";
        private T Get<T>(string name) where T:FrameworkElement { return (T)Window.FindName(name); }
        private static Brush BrushOf(string value) { var b=(Brush)new BrushConverter().ConvertFromString(value); b.Freeze(); return b; }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        public DisplayCheck()
        {
            using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("DisplayCheck.xaml"))
                Window=(Window)XamlReader.Load(file);
            Window.SourceInitialized+=delegate {
                int dark=1;
                DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle,20,ref dark,sizeof(int));
            };
            Window.Closed+=delegate { closed=true; Stop(false); };
            Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape) { Window.Close(); e.Handled=true; } };
            Window.Loaded+=async delegate { await Refresh(); };
            Get<Button>("Reload").Click+=async delegate { await Refresh(); };
            Get<Button>("Copy").Click+=delegate { Copy(); };
            Get<Button>("Watch").Click+=delegate { if(timer.IsEnabled) Stop(true); else Start(); };
            timer.Tick+=async delegate { await Poll(); };
        }

        internal static string Report(VideoSample sample,string week,IEnumerable<DisplayEvent> recent,IEnumerable<DisplayEvent> live)
        {
            var lines=new List<string> { "AW39 Switch | Windows display check | Local time",week };
            if (sample!=null) lines.AddRange(sample.Lines());
            if (live.Any()) {
                lines.Add("Watch | most recent first");
                lines.AddRange(live.Select(x=>x.Line));
            }
            lines.Add("Windows events | past 24 hours | most recent first");
            lines.AddRange(recent.Select(x=>x.Line));
            lines.Add(Tip);
            return String.Join(Environment.NewLine,lines);
        }

        internal static int ConsoleReport()
        {
            var sample=VideoSample.Read();
            Console.WriteLine(Report(sample,DisplayHistory.GraphicsWeek(),DisplayHistory.Recent(),new DisplayEvent[0]).Replace("·","|"));
            return sample.Error==null && sample.Monitor!=null ? 0 : 1;
        }
        private void Copy()
        {
            try {
                Clipboard.SetText(Report(current,summary,history,watch.Entries));
                Get<TextBlock>("Note").Text="Copied display modes and event times. The report contains no screen images or device serial numbers.";
            } catch(ExternalException) { Get<TextBlock>("Note").Text="Windows clipboard is busy. Try Copy report again."; }
        }
        internal void ShowState(VideoSample sample,string week,List<DisplayEvent> events)
        {
            current=sample; summary=week; history=events;
            ShowMode();
            Get<TextBlock>("Week").Text=week;
            Get<TextBlock>("Week").Foreground=week.Contains("·  0 graphics crashes") && week.Contains("·  0 NVIDIA resets") ? Muted : Amber;
            Draw();
        }
        private void ShowMode()
        {
            var mode=current.Monitor;
            var signal=Get<TextBlock>("Signal");
            signal.Foreground=mode==null ? Amber : Green;
            signal.Text=mode==null ? (current.Error ?? "AW39 missing from Windows") :
                mode.Width+" × "+mode.Height+"   ·   "+mode.Hz.ToString("0.##",CultureInfo.InvariantCulture)+" Hz"+
                (mode.Bits>0 ? "   ·   "+mode.Bits+"-bit" : "")+(mode.Color!=null ? " "+mode.Color : "");
            Get<TextBlock>("Details").Text=mode==null ? "Windows needs an active local video connection." :
                "AW3926QW   ·   "+mode.Connection+"   ·   "+mode.Identifier;
            Get<TextBlock>("Other").Text=current.Error==null ? current.Others : "Other display states unknown";
        }
        private void Draw()
        {
            var rows=Get<StackPanel>("Rows");
            rows.Children.Clear();
            if (watch.Entries.Count>0) {
                foreach(var e in watch.Entries) AddRow(rows,e);
                rows.Children.Add(new Border { Background=BrushOf("#384350"),Height=1,Margin=new Thickness(10,6,10,6) });
            }
            foreach(var e in history) AddRow(rows,e);
            if(rows.Children.Count==0)
                rows.Children.Add(new TextBlock { Text="No matching events recorded in the past 24 hours.", Foreground=Muted,Margin=new Thickness(12) });
            Get<ScrollViewer>("Timeline").ScrollToTop();
        }
        private static void AddRow(StackPanel rows,DisplayEvent entry)
        {
            var row=new Grid { Margin=new Thickness(9,5,9,5) };
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(88)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var stamp=new TextBlock { Text=entry.When.ToString("HH:mm:ss",CultureInfo.InvariantCulture),FontFamily=new FontFamily("Consolas"),
                FontSize=13,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,ToolTip=entry.When.ToString("yyyy-MM-dd HH:mm:ss.fff") };
            var detail=new TextBlock { Text=entry.Text,TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=entry.Warning?Amber:Normal };
            Grid.SetColumn(detail,1);
            row.Children.Add(stamp); row.Children.Add(detail);
            rows.Children.Add(row);
        }
        internal async Task Refresh()
        {
            if (closed || timer.IsEnabled || reading) return;
            reading=true;
            Get<Button>("Reload").IsEnabled=Get<Button>("Watch").IsEnabled=Get<Button>("Copy").IsEnabled=false;
            try {
                var data=await Task.Run(()=>new { State=VideoSample.Read(), Week=DisplayHistory.GraphicsWeek(), Events=DisplayHistory.Recent() });
                if (closed) return;
                ShowState(data.State,data.Week,data.Events);
                Get<TextBlock>("Note").Text=Tip;
            } catch(Exception) { if (!closed) Get<TextBlock>("Note").Text="Windows could not read the display history. Try Refresh again."; }
            finally {
                reading=false;
                if (!closed) Get<Button>("Reload").IsEnabled=Get<Button>("Watch").IsEnabled=Get<Button>("Copy").IsEnabled=true;
            }
        }
        private async void Start()
        {
            if (closed || reading || timer.IsEnabled) return;
            generation++;
            watch=new LinkTimeline();
            Get<Button>("Reload").IsEnabled=false;
            Get<Button>("Watch").Content="Stop watching";
            Get<TextBlock>("Title").Text="Watching display paths";
            Get<TextBlock>("Scope").Text="120 s remaining";
            Get<TextBlock>("Note").Text="Only changes in Windows display paths are recorded here. No video, audio or key presses are captured. Start a new watch to clear this sample.";
            elapsed.Restart();
            timer.Start();
            await Poll();
        }
        private async Task Poll()
        {
            if (closed || !timer.IsEnabled || reading) return;
            if (elapsed.Elapsed.TotalSeconds>=120) { Stop(true); return; }
            int started=generation;
            reading=true;
            try {
                var next=await Task.Run(()=>VideoSample.Read());
                if (closed || started!=generation) return;
                current=next;
                if(watch.Observe(current,elapsed.Elapsed,DateTime.Now)) {
                    ShowMode();
                    Draw();
                }
                Get<TextBlock>("Scope").Text=Math.Max(0,120-(int)elapsed.Elapsed.TotalSeconds)+" s remaining";
            } finally { reading=false; }
        }
        private async void Stop(bool show)
        {
            generation++;
            timer.Stop();
            elapsed.Stop();
            if(!show || closed) return;
            watch.Add(DateTime.Now,"Watch finished  ·  "+DisplayHistory.Duration(elapsed.Elapsed));
            Get<Button>("Watch").Content="Watch for 2 minutes";
            Get<Button>("Reload").IsEnabled=true;
            Get<TextBlock>("Title").Text="Watch and Windows events";
            Get<TextBlock>("Scope").Text="Most recent first  ·  local time";
            Draw();
            if (!reading) await Refresh();
            else Get<TextBlock>("Note").Text=Tip;
        }
    }
}
