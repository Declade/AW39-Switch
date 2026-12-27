using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private static int assertions;
        private static void Verify(bool value,string label)
        {
            if (!value) throw new Exception("Failed: "+label);
            assertions++;
        }
        private void SimulateClick(string name)
        {
            var control=Get<Button>(name);
            Verify(control.IsEnabled,"expected enabled "+name);
            control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        private async Task Idle()
        {
            for(int j=0;j<800 && busy;j++) await Task.Delay(10);
            Verify(!busy,"UI idle");
        }
        private void Snapshot(string directory,string name)
        {
            if (directory==null) return;
            var grid=Get<Grid>("Root");
            grid.Measure(new Size(928,678));
            grid.Arrange(new Rect(0,0,928,678));
            grid.UpdateLayout();
            var render=new RenderTargetBitmap(928,678,96,96,PixelFormats.Pbgra32);
            render.Render(grid);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(render));
            using (var file=File.Create(Path.Combine(directory,name+".png"))) encoder.Save(file);
        }
        private void PairPreview(string directory)
        {
            var old=last;
            var stored=settings.Presets[0];
            var draft=drafts[0];
            var slot=index;
            index=0;
            drafts[0]=new Profile("Work Mac + PC",Layout.Halves,Port.USBC,Port.DisplayPort,Port.HDMI2){Confirmed=true};
            settings.Presets[0]=Draft.Copy();
            State(new PanelState(0x24,0x0F1B,0x6E4F));
            Redraw();Guide();
            Verify(Active(Draft) && !Dirty && Get<TextBlock>("Feedback").Text.Contains("Mac on the left"),"verified split guidance");
            Verify(Get<CheckBox>("FollowMouse").IsChecked==false && !followTimer.IsEnabled,"opt in only");
            Snapshot(directory,"WorkMac");
            Verify(Get<CheckBox>("FollowMouse").ActualWidth>=120 && Get<TextBlock>("Feedback").ActualHeight>=32,"follow label and help fit");
            drafts[0]=draft;
            settings.Presets[0]=stored;
            index=slot;
            State(old);Redraw();Guide();
        }
        private void DiagnosticView(string directory)
        {
            Verify(Program.Parse(new[]{"--display-check"})=="display-check" && Program.Parse(new[]{"--link"})=="link"
                && Program.Parse(new[]{"--link","--full"})==null,"standalone command parser");
            var check=new DisplayCheck();
            try {
                var now=new DateTime(2026,1,1,9,31,49);
                var example=new [] {
                    new DisplayEvent(now,"AW39 detected  ·  DELA2F9  ·  12.1 s since removal"),
                    new DisplayEvent(now.AddSeconds(-12.1),"AW39 removed  ·  DELA2FB",true),
                    new DisplayEvent(now.AddSeconds(-84),"AW39 detected  ·  DELA2FB  ·  11.8 s since removal"),
                    new DisplayEvent(now.AddSeconds(-95.8),"AW39 removed  ·  DELA2FB",true),
                    new DisplayEvent(now.AddSeconds(-124),"Desktop Window Manager exited",true),
                    new DisplayEvent(now.AddSeconds(-129),"Desktop Window Manager fault",true),
                    new DisplayEvent(now.AddSeconds(-141),"AW39 removed  ·  DELA2FB",true)
                }.ToList();
                check.ShowState(SwitchTests.Sample(true,true),"Last 7 days  ·  4 graphics crashes (0x116)  ·  11 NVIDIA resets logged",example);
                var container=(Grid)check.Window.FindName("Body");
                var size=new Size(678,571);
                container.Measure(size);
                container.Arrange(new Rect(size));
                container.UpdateLayout();
                Verify(((TextBlock)check.Window.FindName("Signal")).Text.Contains("165 Hz") &&
                    ((StackPanel)check.Window.FindName("Rows")).Children.Count==7,"display mode and events");
                Verify(((Button)check.Window.FindName("Watch")).ActualHeight>=37,"watch button fits");
                if(directory!=null) {
                    var image=new RenderTargetBitmap(678,571,96,96,PixelFormats.Pbgra32);
                    var visual=new DrawingVisual();
                    using(var dc=visual.RenderOpen()) dc.DrawRectangle(check.Window.Background,null,new Rect(size));
                    image.Render(visual); image.Render(container);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using(var file=File.Create(Path.Combine(directory,"DisplayCheck.png"))) encoder.Save(file);
                }
                check.ShowState(SwitchTests.Sample(false,true),"",example);
                Verify(((TextBlock)check.Window.FindName("Signal")).Text.Contains("missing") &&
                    ((TextBlock)check.Window.FindName("Other")).Text.Contains("PG278QR"),"one display absent");
            } finally { check.Window.Close(); }
        }
        private async Task CheckAutomaticHandoff(EmulatedPanel device)
        {
            // Both the cursor and the monitor are emulated. No desktop input.
            var bounds=new System.Drawing.Rectangle(1440,0,2560,2160);
            var pos=new System.Drawing.Point(1850,820);
            int moves=0;
            bool held=false,visible=true;
            readPointer=delegate(out System.Drawing.Point p) {p=pos;return true;};
            placePointer=(x,y)=>{moves++;pos=new System.Drawing.Point(x,y);return true;};
            pointerShown=()=>visible;
            heldKeys=()=>held;
            probeHub=()=>device.Hub;
            describeHub=()=>"Test USB";
            followBounds=()=>bounds;
            device.Current=new PanelState(0x24,0x0F1B,0x6E4F);
            State(device.Current);
            EnableFollow(true);
            FollowTick();
            Verify(owner==true && route.Side==BorderSide.Left && moves==0,"initial hub detection never moves the pointer");
            Verify(bounds.Contains(FollowNotice.Position(bounds)),"USB acknowledgement inside Windows pane");
            storageWarning=()=>WindowsHub.Drive;
            await Task.Delay(360);
            FollowTick();
            pos.X=230;
            FollowTick();
            await Idle();
            Verify(settings.FollowMouse && store.Load().FollowMouse && device.Hub && moves==0 && !device.Calls.Any() &&
                Get<TextBlock>("Feedback").Text==WindowsHub.Drive,"storage blocks a crossing without disabling Follow mouse");
            SimulateClick("UsbSwitch"); await Idle();
            Verify(device.Hub && !device.Calls.Any() && Get<TextBlock>("Feedback").Text==WindowsHub.Drive,
                "storage also blocks manual departure");
            storageWarning=()=>null;
            await Task.Delay(360);
            FollowTick();
            Verify(!busy && !device.Calls.Any(),"unplugging storage cannot trigger a delayed handoff");
            pos.X=1850;FollowTick();
            pos.X=230; // From the AW39 directly across most of the ASUS.
            FollowTick();
            await Idle();
            Verify(!device.Hub && owner==false && device.Calls.SequenceEqual(new[]{"E7 FF00"}),"one automatic outbound action");
            Verify(moves==1 && route.Inside(pos,bounds),"park pointer on AW39 after verified departure");
            pos.X=100;
            FollowTick();
            Verify(!busy && !device.Hub && device.Calls.Count==1,"cannot switch while the other computer owns USB");
            device.Hub=true;
            nextHubCheck=0;
            FollowTick();
            await Idle();
            Verify(moves==2 && owner==true && pos==route.Landing(bounds) && settings.FollowMouse,
                "return lands in the Windows pane and keeps following");
            Verify(Get<TextBlock>("UsbHint").Text=="On Windows" && device.Calls.Count==1,"arrival never sends a second USB switch");
            await Task.Delay(360);
            foreach (int block in new[]{1,2,3,4}) {
                pos.X=1800;FollowTick();
                held=block==1;visible=block!=2;sessionAway=block==3;sleeping=block==4;
                pos.X=100;FollowTick();
                held=false;visible=true;sessionAway=sleeping=false;
                Verify(!busy && device.Hub && device.Calls.Count==1,"no action during drag, hidden pointer, lock or sleep");
            }
            EnableFollow(false);
        }
        private async Task Exercise(EmulatedPanel device,string directory,bool countdown)
        {
            Verify(Program.Parse(new string[0])=="show" && Program.Parse(new [] {"--toggle","1"})=="slot1" &&
                Program.Parse(new [] {"--stack"})=="stack" && Program.Parse(new [] {"--share"})=="share" &&
                Program.Parse(new [] {"--full"})=="full" && Program.Parse(new [] {"--toggle","0"})==null, "command parser");
            Refresh(false); await Idle();
            Verify(connected && device.Calls.Count==0,"read-only startup");
            Verify(Program.Parse(new[]{"--usb-status"})=="usb-status" && Program.Parse(new[]{"--usb"})=="usb" &&
                Program.Parse(new[]{"--usb","--full"})==null,"USB commands are separate");
            probeHub=()=>device.Hub;
            describeHub=()=>"USB receivers test";
            heldKeys=()=>false;
            Snapshot(directory,"Editor");
            PairPreview(directory);
            SimulateClick("UsbCheck");
            Verify(Get<TextBlock>("Feedback").Text=="USB receivers test" && !busy && device.Calls.Count==0,"read-only receiver check");
            EnableFollow(true);
            Verify(settings.FollowMouse && store.Load().FollowMouse && !followTimer.IsEnabled && device.Calls.Count==0,
                "follow preference, no monitor writes, no desktop observer in mock");
            EnableFollow(false);
            Verify(!settings.FollowMouse && !store.Load().FollowMouse && device.Calls.Count==0,"follow off");
            SimulateClick("UsbSwitch"); await Idle();
            Verify(device.Calls.Count==0 && Get<TextBlock>("Feedback").Text.Contains("split"),"no USB change while full screen");
            DiagnosticView(directory);
            Verify(Get<Button>("ToTray").TranslatePoint(new Point(0,Get<Button>("ToTray").ActualHeight),Get<Grid>("Root")).Y<=659,
                "tray button inside sidebar");
            ShareChecks(directory);
            SimulateClick("Aliases");
            Verify(Modal,"port names");
            Snapshot(directory,"Inputs");
            cancelDialog();
            SimulateClick("Rename");
            Verify(Modal,"rename");
            cancelDialog();
            foreach(var l in Layouts.Choices) {
                Select(3); Choose(l);
                Verify(Get<Grid>("Preview").Children.Count==l.Count(),"preview "+l);
                Snapshot(directory,l.ToString());
            }
            Verify(device.Calls.Count==0,"no writes during edit");
            Select(0);
            Dispatch("slot1"); await Idle();
            Verify(!Modal && last.Mode==Layout.StackRight && last.Input(2)==Port.HDMI2,"slot 1");
            Snapshot(directory,"Active");
            int writesBefore=device.Calls.Count;
            bool held=true;
            heldKeys=()=>held;
            Dispatch("usb");
            Verify(usbBusy && busy && device.Calls.Count==writesBefore,"wait for key release");
            Dispatch("usb"); Dispatch("full"); Dispatch("slot1");
            held=false;
            await Idle();
            Verify(device.Calls.Count==writesBefore+1 && device.Calls.Last()=="E7 FF00" && !device.Hub &&
                !pendingFull && last.Mode==Layout.StackRight && !Modal,"USB is exclusive and no queued video commands");
            SimulateClick("UsbSwitch"); await Idle();
            Verify(device.Hub && last.Mode==Layout.StackRight && Get<TextBlock>("Feedback").Text.Contains("received"),"USB return");
            Snapshot(directory,"Usb");
            Dispatch("slot1"); await Idle();
            Verify(!Modal && last.Mode==Layout.Single,"toggle");
            Dispatch("slot2"); await Idle();
            Verify(!Modal && last.Mode==Layout.StackRight && last.Input(2)==Port.HDMI1,"slot 2");
            Dispatch("full"); await Idle();
            Verify(last.Mode==Layout.Single,"dedicated return");
            Select(2);
            SimulateClick("Apply"); await Idle();
            Verify(trial!=null && Modal,"trial starts");
            Snapshot(directory,"Trial");
            if (countdown) { await Task.Delay(20700); await Idle(); }
            else { cancelDialog(); await Idle(); }
            Verify(!Modal && trial==null && last.Mode==Layout.Single,"restore after countdown or cancel");
            SimulateClick("Apply"); await Idle();
            var actions=(StackPanel)Get<StackPanel>("Dialog").Children.Cast<UIElement>().Last();
            ((Button)actions.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Verify(!Modal && trial==null && last.Mode==Layout.Columns && store.Load().Presets[2].Confirmed,"keep and persist");
            Select(0);
            SimulateClick("Capture"); await Idle();
            Verify(Dirty && Draft.Layout==Layout.Columns,"copy active");
            SimulateClick("Save");
            Verify(!Dirty && store.Load().Presets[0].Layout==Layout.Columns,"save");
            SimulateClick("Stack"); await Idle();
            Verify(last.Mode==Layout.StackRight && last.Input(0)==Port.DisplayPort && last.Input(1)==Port.USBC &&
                last.Input(2)==Port.HDMI2 && store.Load().Presets[0].Layout==Layout.Columns,"original split keeps saved preset");
            Dispatch("stack"); await Idle();
            Verify(last.Mode==Layout.Single && Draft.Layout==Layout.Columns,"original split toggles to full without changing editor");
            Dispatch("full"); await Idle();
            Verify(device.Current.Mode==Layout.Single && device.Current.Main==Port.DisplayPort,"ended on PC");
            device.ReadErrors=1;
            Refresh(false); await Idle();
            Verify(!connected && !Get<Button>("Apply").IsEnabled,"disconnect");
            Snapshot(directory,"Offline");
            Refresh(false); await Idle();
            Verify(connected,"reconnect");
            device.Current=new PanelState(0,0x0F12,0x6E5B);
            Refresh(false); await Idle();
            Verify(settings.Home==Port.DisplayPort && last.Main==Port.HDMI2,"observed HDMI 2 on DP host");
            Dispatch("full"); await Idle();
            Verify(last.Main==Port.DisplayPort && last.Mode==Layout.Single,"return to PC from HDMI");
            Dispatch("slot2");
            Dispatch("full");
            await Task.Delay(110); await Idle();
            Verify(last.Mode==Layout.Single && last.Main==Port.DisplayPort,"return requested during switch");
        }
        private void ShareChecks(string directory)
        {
            SimulateClick("SharingPage");
            Verify(demo && capture==null && frame.Draft.Width==1600 && frame.Draft.Height==900,"private demonstration");
            Snapshot(directory,"Sharing");
            SimulateClick("HelpShare");
            Snapshot(directory,"Instructions");
            cancelDialog();
            SimulateClick("View1");
            Verify(frame.Slots[0]==frame.Draft,"store region");
            SimulateClick("Present");
            Verify(frame.Visible && audience!=null && audience.Title=="ShareFrame Audience" && live.Source!=null,"separate output");
            var old=frame.Published;
            EditFrame(frame.At(0,0,1280),false);
            Verify(frame.Published==old && frame.Draft!=old && liveBitmap.PixelWidth==1600,"draft stays private");
            EditFrame(frame.Draft,true);
            Verify(frame.Published==frame.Draft && liveBitmap.PixelWidth==1280,"commit after release");
            SimulateClick("Present");
            SimulateClick("View1");
            Verify(frame.Paused && live.Source==null && frame.Draft==old && frame.Published!=old,"hidden view stays hidden");
            Snapshot(directory,"Private");
            SimulateClick("Present");
            Verify(frame.Published==old && frame.Visible,"resume preview");
            PauseForSwitch();
            Verify(frame.Paused && live.Source==null,"switch blanks output");
            var pattern=new byte[640*360*4];
            for (int i=0;i<640*360;i++) {pattern[i*4]=(byte)(i%640>=160 && i%640<480 && i/640>=90 && i/640<270?51:238);}
            Receive(pattern,640,360);
            Verify(frame.Paused && live.Source==null && frame.Slots[0].IsEmpty,"resize hides and resets");
            EditFrame(frame.At(320,180,320),true);
            Present();
            byte[] output=new byte[320*180*4];
            liveBitmap.CopyPixels(output,320*4,0);
            Verify(liveBitmap.PixelWidth==320 && liveBitmap.PixelHeight==180 &&
                Enumerable.Range(0,320*180).All(i=>output[i*4]==51),"no out-of-frame pixels in audience");
            for (int a=-2000;a<4000;a+=71) {
                var test=frame.At(a,250-a,Math.Abs(a)*.37);
                Verify(test.X>=0 && test.Y>=0 && test.X+test.Width<=640 && test.Y+test.Height<=360 &&
                    test.Width*9==test.Height*16,"crop stays in bounds");
                var resized=frame.Corner(new Point(640,360),new Point(a,1000-a),-1,-1);
                Verify(resized.X>=0 && resized.Y>=0 && resized.X+resized.Width==640 && resized.Y+resized.Height==360 &&
                    resized.Width*9==resized.Height*16,"fixed corner");
            }
            SimulateClick("StopShare");
            Verify(audience==null && demo && !frame.Output && capture==null,"stop clears live output");
            SimulateClick("LayoutsPage");
        }
        [STAThread] public static int Main(string[] args)
        {
            string temp=Path.Combine(Path.GetTempPath(),"Aw39-ui-"+Guid.NewGuid().ToString("N"));
            var files=new SettingsStore(temp);
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate {
                int code=0;
                try {
                    var p=new EmulatedPanel();
                    var ui=new Editor(p,files,Preferences.Defaults(),false);
                    await ui.Exercise(p,args.Length==0?null:args[0],args.Contains("--countdown"));
                    ui.window.Close();
                    var crossingPanel=new EmulatedPanel();
                    var crossingUi=new Editor(crossingPanel,files,Preferences.Defaults(),false);
                    await crossingUi.CheckAutomaticHandoff(crossingPanel);
                    crossingUi.window.Close();
                    Console.WriteLine("Passed {0} editor checks including automatic departure and return. All commands used an emulated display.",assertions);
                } catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); code=1; }
                finally {
                    if (File.Exists(files.Path)) File.Delete(files.Path);
                    if (Directory.Exists(temp)) Directory.Delete(temp,false);
                    app.Shutdown(code);
                }
            };
            return app.Run();
        }
    }
}
