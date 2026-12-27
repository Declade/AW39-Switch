using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using ScreenRect=System.Drawing.Rectangle;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private readonly Framing frame=new Framing();
        private static readonly int[] sizes={1280,1600,1920,0};
        private const string AudienceName="ShareFrame Audience";
        private WindowsCapture capture;
        private byte[] picture;
        private WriteableBitmap inputBitmap,cropBitmap,liveBitmap;
        private Window audience;
        private Image live;
        private TextBlock hiddenLabel;
        private Forms.Screen display;
        private FrameGuide guide;
        private bool demo=true, picking, windowSource, shareInitialized, ending;
        private bool blankKey,focusKey;
        private int sourceTicket;

        private void SetupSharing()
        {
            Click("LayoutsPage",delegate { Page(false); });
            Click("SharingPage",delegate { Page(true); });
            Click("ShareTray",Hide);
            Click("HelpShare",SharingHelp);
            Click("StopShare",StopSharing);
            Click("ChooseSource",ChooseSource);
            Get<CheckBox>("BorderToggle").Click+=delegate { SyncGuide(); };
            Click("Present",Present);
            Click("Front",ShowAudience);
            Click("EndAudience",CloseAudience);
            Click("CenterCrop",delegate { if(frame.Ready) EditFrame(frame.At(frame.Width/2.0,frame.Height/2.0,frame.Draft.Width),true); });
            for (int i=0;i<4;i++) {
                int width=sizes[i];
                var b=new Button { Content=width==0?"Fit all":width+" × "+width*9/16, FontSize=13,
                    Padding=new Thickness(1,3,1,3), Margin=new Thickness(3,0,3,0) };
                b.Click+=delegate { EditFrame(width==0 ? frame.Whole : frame.At(frame.Mid.X,frame.Mid.Y,width),true); };
                Get<UniformGrid>("Sizes").Children.Add(b);
            }
            for (int i=0;i<3;i++) {
                int n=i;
                Click("View"+(i+1),delegate {
                    if (frame.Slots[n].IsEmpty || (Keyboard.Modifiers & ModifierKeys.Alt)!=0) {
                        frame.Slots[n]=frame.Draft; ShareState();
                    } else EditFrame(frame.Slots[n],true);
                });
            }
            StageEvents();
            Page(false);
        }

        private void Page(bool sharing)
        {
            if (Modal) return;
            Get<Grid>("Sharing").Visibility=sharing?Visibility.Visible:Visibility.Collapsed;
            Get<Grid>("Workspace").Visibility=sharing?Visibility.Collapsed:Visibility.Visible;
            StyleChoice(Get<Button>("LayoutsPage"),!sharing,false);
            StyleChoice(Get<Button>("SharingPage"),sharing,false);
            if (!sharing) return;
            if (!shareInitialized) Sample();
            ShareState(); Paint(true);
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(DrawFrame));
        }
        private void SharingHelp()
        {
            var list=OpenDialog("Share a window in Teams",
                "1. Choose a source. Select one app for privacy, or a display for work across apps.\n\n"+
                "2. Drag the frame over your content. Resize a corner or select Fit all. Click a numbered slot to save a view. Alt-click to replace it.\n\n"+
                "3. Open the audience window. In Teams choose Share → Window → ShareFrame Audience. Check the preview and keep that window open.\n\n"+
                "4. Hide the audience view before moving private content. Display captures can include notifications and other windows. End sharing in Teams, then click Stop here.",Dismiss);
            var done=new Button { Content="Got it", Width=102, Height=37, HorizontalAlignment=HorizontalAlignment.Right,
                Style=(Style)window.FindResource("Primary"), IsDefault=true };
            done.Click+=delegate { Dismiss(); };
            list.Children.Add(done); done.Focus();
        }
        private void Message(string text)
        {
            var info=Get<TextBlock>("ShareNote");
            info.Text=text;
            info.ToolTip=text;
        }
        private void Sample()
        {
            shareInitialized=true;
            demo=true; windowSource=false; display=null;
            Get<TextBlock>("SourceTitle").Text="Sample ultrawide";
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Desktop.png")){
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var source=new FormatConvertedBitmap(decoder.Frames[0],PixelFormats.Bgr32,null,0);
                var pixels=new byte[source.PixelWidth*source.PixelHeight*4];
                source.CopyPixels(pixels,source.PixelWidth*4,0);
                Receive(pixels,source.PixelWidth,source.PixelHeight);
            }
            Message("This is a demo. Choose a source to preview your own screen or window.");
        }
        private void ClearPicture()
        {
            frame.Clear();
            if (dragging) CancelFrameDrag();
            picture=null;
            inputBitmap=cropBitmap=liveBitmap=null;
            Get<Image>("SourceImage").Source=null;
            Get<Image>("AudiencePreview").Source=null;
            Blank();
            ShareState();
        }
        private void Blank()
        {
            frame.Hide();
            if (live!=null) live.Source=null;
            if (hiddenLabel!=null) hiddenLabel.Visibility=Visibility.Visible;
        }
        private void Detach()
        {
            sourceTicket++;
            var old=capture;
            capture=null;
            if(old!=null) old.Dispose();
            if (interactive && hwnd!=IntPtr.Zero) WindowsCapture.SetPrivateControls(hwnd,false);
            display=null;
            windowSource=false;
            Get<TextBlock>("SourceTitle").ToolTip=null;
            ClearPicture();
            SharingHotkeys();
        }
        private void StopSharing()
        {
            CloseAudience();
            Detach();
            Sample();
            ShareState(); UpdateTray();
        }
        private void PauseForSwitch()
        {
            if (!shareInitialized) return;
            if (capture!=null || picking) {
                picking=false;
                Detach();
                Get<TextBlock>("SourceTitle").Text="Sharing paused";
                Message("The display changed. Choose a source again and check the frame before resuming.");
            } else if (frame.Output) Blank();
            ShareState();
        }
        private void LoseSource(string reason)
        {
            Detach();
            Get<TextBlock>("SourceTitle").Text="Capture stopped";
            Message(reason+" Choose a source to start again.");
            ShareState(); UpdateTray();
        }

        private async void ChooseSource()
        {
            if (picking || busy || Modal) return;
            Blank();
            picking=true;
            ShareState();
            int request=++sourceTicket;
            try {
                var item=await WindowsCapture.Pick(hwnd);
                if (ending || request!=sourceTicket) return;
                if (item==null) { Message("Selection cancelled. Check your preview before resuming."); return; }
                UseSource(item);
            } catch(Exception e) {
                if (!ending) LoseSource(e.GetBaseException().Message);
            } finally {
                picking=false;
                if (!ending) { ShareState(); UpdateTray(); }
            }
        }

        private void UseSource(Windows.Graphics.Capture.GraphicsCaptureItem item)
        {
            var owner=WindowsCapture.SourceWindow(item);
            var monitor=WindowsCapture.Monitor(item);
            if (owner==hwnd || (audience!=null && owner==new WindowInteropHelper(audience).Handle) ||
                item.DisplayName==AudienceName || item.DisplayName==window.Title)
                throw new InvalidOperationException("Choose the content to show, outside AW39 Switch.");
            Detach();
            demo=false;
            windowSource=owner!=IntPtr.Zero;
            if (!windowSource) {
                var all=Forms.Screen.AllScreens;
                display=all.FirstOrDefault(s=>ScreenHandle(s)==monitor);
                if (display==null && monitor==IntPtr.Zero) {
                    var matches=all.Where(s=>s.Bounds.Width==item.Size.Width && s.Bounds.Height==item.Size.Height).ToArray();
                    if (matches.Length==1) display=matches[0];
                    else windowSource=matches.Length==0;
                }
            }
            bool controlsHidden=WindowsCapture.SetPrivateControls(hwnd,true);
            if (!controlsHidden && !windowSource)
                throw new InvalidOperationException("Windows could not exclude the private controls. Choose an application window.");
            var next=new WindowsCapture(item);
            capture=next;
            next.Received+=(data,w,h)=>{ if (capture==next) Receive(data,w,h); };
            next.Resized+=delegate {
                if (capture!=next) return;
                ClearPicture();
                Message("Source resized. Check the new frame before showing the audience.");
            };
            next.Ended+=reason=>{ if (capture==next) LoseSource(reason); };
            Get<TextBlock>("SourceTitle").Text=item.DisplayName;
            Get<TextBlock>("SourceTitle").ToolTip=item.DisplayName;
            Message(windowSource ? "Check the selected window before making it visible." :
                "Display capture includes notifications. Keep the audience window outside the frame.");
            if (!windowSource && audience!=null) next.ExcludeAudience(new WindowInteropHelper(audience).Handle);
            next.Start();
            SharingHotkeys();
            if (audience!=null) PlaceAudience();
        }

        private void Receive(byte[] data,int w,int h)
        {
            if (ending) return;
            bool reset=frame.Width!=w || frame.Height!=h;
            if (reset) {
                Blank();
                frame.Reset(w,h,windowSource);
                inputBitmap=cropBitmap=liveBitmap=null;
            }
            picture=data;
            if (reset) ShareState();
            Paint(false);
        }
        private void EditFrame(Int32Rect box,bool commit)
        {
            if (!frame.Ready) return;
            frame.Edit(box,commit);
            if (commit && frame.Visible && NeedsSpace() && OverlapsFrame() && !PlaceAudience()) Blank();
            ShareState();
            Paint(false);
        }
        private void Paint(bool force)
        {
            if (picture==null || !frame.Ready) return;
            if (force || (Get<Grid>("Sharing").Visibility==Visibility.Visible &&
                          (!interactive || (window.IsVisible && window.WindowState!=WindowState.Minimized)))) {
                UpdateBitmap(Get<Image>("SourceImage"),ref inputBitmap,frame.Whole);
                UpdateBitmap(Get<Image>("AudiencePreview"),ref cropBitmap,frame.Draft);
            }
            if (frame.Visible && live!=null) {
                // Use a separate buffer for the public window. It contains only the committed crop.
                UpdateBitmap(live,ref liveBitmap,frame.Published);
                hiddenLabel.Visibility=Visibility.Collapsed;
            }
        }
        private void UpdateBitmap(Image target,ref WriteableBitmap current,Int32Rect crop)
        {
            if (current==null || current.PixelWidth!=crop.Width || current.PixelHeight!=crop.Height)
                current=new WriteableBitmap(crop.Width,crop.Height,96,96,PixelFormats.Bgr32,null);
            current.WritePixels(new Int32Rect(0,0,crop.Width,crop.Height),picture,frame.Width*4,(crop.Y*frame.Width+crop.X)*4);
            if (!ReferenceEquals(target.Source,current)) target.Source=current;
        }
        private void Present()
        {
            if (frame.Visible) { Blank(); ShareState(); UpdateTray(); return; }
            if (!frame.Ready || picking || frame.Editing || busy) return;
            bool open=audience==null;
            if (open) MakeAudience();
            if (NeedsSpace() && (open || OverlapsFrame()) && !PlaceAudience()) {
                if (open) CloseAudience();
                ShareState(); UpdateTray(); return;
            }
            frame.Show();
            Paint(true);
            if (open) ShowAudience();
            ShareState(); UpdateTray();
        }
        private void MakeAudience()
        {
            live=new Image { Stretch=Stretch.Uniform };
            hiddenLabel=Text("Presentation paused",26,White,true);
            hiddenLabel.HorizontalAlignment=HorizontalAlignment.Center;
            audience=new Window { Title=AudienceName, Width=1280, Height=758, MinWidth=320, MinHeight=216,
                Background=Ink("#090D15"), WindowStartupLocation=WindowStartupLocation.CenterScreen, Icon=window.Icon,
                Content=new Grid { Children={live,hiddenLabel} } };
            audience.Closed+=delegate {
                if (capture!=null) capture.ExcludeAudience(IntPtr.Zero);
                audience=null; live=null; hiddenLabel=null; liveBitmap=null;
                frame.Close(); SharingHotkeys();
                if (!ending) { ShareState(); UpdateTray(); }
            };
            audience.SourceInitialized+=delegate {
                if (capture!=null && !windowSource) capture.ExcludeAudience(new WindowInteropHelper(audience).Handle);
            };
            audience.LocationChanged+=delegate { GuardOverlap(); };
            audience.SizeChanged+=delegate { GuardOverlap(); };
            if (interactive) new WindowInteropHelper(audience).EnsureHandle();
            SharingHotkeys();
        }
        private void ShowAudience()
        {
            if (audience==null || !interactive) return;
            if (audience.WindowState==WindowState.Minimized) audience.WindowState=WindowState.Normal;
            bool opening=!audience.IsVisible;
            positioning=true;
            try { audience.Show(); }
            finally { positioning=false; }
            audience.Activate();
            if (opening || OverlapsFrame()) PlaceAudience();
        }
        private void CloseAudience() { if (audience!=null) audience.Close(); }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(System.Drawing.Point point,uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        private static IntPtr ScreenHandle(Forms.Screen screen)
        {
            return MonitorFromPoint(new System.Drawing.Point(screen.Bounds.X+2,screen.Bounds.Y+2),0);
        }
        private bool positioning;
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
        private bool NeedsSpace()
        {
            return interactive && display!=null && capture!=null && !capture.OutputExcluded && frame.Ready;
        }
        private bool OverlapsFrame()
        {
            if (audience==null || display==null || !frame.Ready) return false;
            NativeRect rect;
            if (!GetWindowRect(new WindowInteropHelper(audience).Handle,out rect)) return true;
            var crop=DisplayRegion.Map(display.Bounds,frame.Visible?frame.Published:frame.Draft,frame.Width,frame.Height);
            return crop.IntersectsWith(ScreenRect.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom));
        }
        private void GuardOverlap()
        {
            if (positioning || !frame.Visible || !NeedsSpace() || !OverlapsFrame()) return;
            Blank(); ShareState(); UpdateTray();
            Message("Paused to avoid a repeated picture. Move the audience window outside the frame, then show it again.");
        }
        private bool PlaceAudience()
        {
            if (audience==null || !interactive) return true;
            var target=new WindowInteropHelper(audience).Handle;
            if (target==IntPtr.Zero) return false;
            Forms.Screen screen=Forms.Screen.AllScreens.Where(s=>display==null || s.DeviceName!=display.DeviceName)
                .OrderByDescending(s=>Math.Min(s.WorkingArea.Width/16,s.WorkingArea.Height/9)).FirstOrDefault();
            var area=(screen??display??Forms.Screen.PrimaryScreen).WorkingArea;
            var avoid=display!=null && screen==null && frame.Ready ?
                DisplayRegion.Map(display.Bounds,frame.Draft,frame.Width,frame.Height) : ScreenRect.Empty;
            int dpi=(int)Math.Max(96,GetDpiForWindow(target));
            var box=DisplayRegion.Place(area,avoid,dpi);
            if (box.IsEmpty && !NeedsSpace()) box=DisplayRegion.Place(area,ScreenRect.Empty,dpi);
            if (box.IsEmpty) {
                Message("No room outside this frame. Make the selection smaller or choose an app window.");
                return false;
            }
            positioning=true;
            try {
                if (!SetWindowPos(target,IntPtr.Zero,box.X,box.Y,box.Width,box.Height,0x14)) return false;
            } finally { positioning=false; }
            GuardOverlap();
            return !NeedsSpace() || !OverlapsFrame();
        }
        private void SyncGuide()
        {
            var toggle=Get<CheckBox>("BorderToggle");
            bool valid=display!=null && frame.Ready && capture!=null && !ending;
            toggle.Visibility=valid?Visibility.Visible:Visibility.Collapsed;
            if (!interactive || !valid || toggle.IsChecked!=true) {
                if (guide!=null) guide.Hide();
                return;
            }
            try {
                if (guide==null) guide=new FrameGuide();
                var region=DisplayRegion.Map(display.Bounds,frame.Draft,frame.Width,frame.Height);
                int line=Math.Max(2,(int)GetDpiForWindow(hwnd)/32);
                if (guide.Position(region,line,frame.Paused||frame.Editing)) return;
            } catch (Exception) { }
            if (guide!=null) guide.Hide();
            toggle.IsChecked=false;
            Message("Windows could not draw a private border. Check the source preview to see your region.");
        }
        private void PointerFrame()
        {
            if (display==null || !frame.Ready || frame.Editing || picking) return;
            var p=Forms.Cursor.Position; var bounds=display.Bounds;
            if (!bounds.Contains(p)) return;
            EditFrame(frame.At((p.X-bounds.X)*frame.Width/(double)bounds.Width,(p.Y-bounds.Y)*frame.Height/(double)bounds.Height,
                frame.Draft==frame.Whole?1280:frame.Draft.Width),true);
        }
        private void SharingHotkeys()
        {
            if (!interactive || hwnd==IntPtr.Zero) return;
            if (blankKey) UnregisterHotKey(hwnd,BaseId+10);
            if (focusKey) UnregisterHotKey(hwnd,BaseId+11);
            blankKey=settings.Shortcuts && !ending && audience!=null && RegisterHotKey(hwnd,BaseId+10,0x4003,0x42);
            focusKey=settings.Shortcuts && !ending && display!=null && RegisterHotKey(hwnd,BaseId+11,0x4003,0x46);
        }
        private void ShutdownSharing()
        {
            ending=true;
            if (guide!=null) { guide.Dispose(); guide=null; }
            if (capture!=null) {capture.Dispose();capture=null;}
            CloseAudience();
            SharingHotkeys();
        }
    }
}
