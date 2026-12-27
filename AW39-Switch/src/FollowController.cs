using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using PixelPoint=System.Drawing.Point;
using Area=System.Drawing.Rectangle;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private readonly Crossing crossing=new Crossing();
        private readonly Stopwatch followClock=Stopwatch.StartNew();
        private readonly DispatcherTimer followTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
        private long nextHubCheck,refreshAfter;
        private int followRevision;
        private bool? owner;
        private int presentReads;
        private bool drawing, followStopped;
        private volatile bool sessionAway, sleeping;
        private Area monitorBounds;
        private PointerEdge route;
        private string routeHint;
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorDescription info);
        [StructLayout(LayoutKind.Sequential)]
        private struct CursorDescription { public int size,flags; public IntPtr cursor; public PixelPoint point; }

        private static bool PointerVisible()
        {
            var info=new CursorDescription {size=Marshal.SizeOf(typeof(CursorDescription))};
            return GetCursorInfo(ref info) && info.flags==1;
        }
        private void SetupFollow()
        {
            Get<CheckBox>("FollowMouse").Click+=delegate {EnableFollow(Get<CheckBox>("FollowMouse").IsChecked==true);};
            Click("OutlineInset",MarkInset);
            followTimer.Tick+=delegate {
                try { FollowTick(); }
                catch(Exception e) { PauseFollowing();Note("Follow mouse stopped. "+e.Message,true); }
            };
            UpdateFollow();
        }
        private void EnableFollow(bool enabled)
        {
            if (busy || Modal || trial!=null || quitting || drawing) {UpdateFollow();return;}
            bool old=settings.FollowMouse;
            settings.FollowMouse=enabled;
            if (!Persist()) {settings.FollowMouse=old;UpdateFollow();return;}
            owner=null;presentReads=0;nextHubCheck=0;
            ResetRoute();
            UpdateFollow();UpdateTray();
            if (enabled) {
                Note("Enable Follow mouse on the Mac too. Use the middle of the divider to switch. Use the ends to reach your other display. Keep drives off the monitor hub.");
                if (interactive && panel is WindowsDdc) refreshAfter=followClock.ElapsedMilliseconds+250;
            } else Note("Follow mouse is off. The picture and USB connection have not changed.");
        }
        private void PauseFollowing()
        {
            settings.FollowMouse=false;
            followTimer.Stop();
            Interlocked.Increment(ref followRevision);
            Persist(); UpdateFollow(); UpdateTray();
        }
        private void StopFollowing()
        {
            followStopped=true;
            followTimer.Stop();
            Interlocked.Increment(ref followRevision);
        }
        private void FollowDisplayChanged()
        {
            Interlocked.Increment(ref followRevision);
            if (window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(new Action(delegate {
                if (!settings.FollowMouse || followStopped) return;
                crossing.Reset(followClock.ElapsedMilliseconds,1600);
                refreshAfter=followClock.ElapsedMilliseconds+1800;
            }));
        }
        private void UpdateFollow()
        {
            var control=Get<CheckBox>("FollowMouse");
            control.IsChecked=settings.FollowMouse;
            control.IsEnabled=!busy && !drawing;
            var hint=Get<TextBlock>("FollowHint");
            bool inset=last!=null && last.Mode.IsInset() && last.Main==Port.DisplayPort && last.Input(1)==Port.USBC;
            Get<Button>("OutlineInset").Visibility=inset ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("OutlineInset").IsEnabled=!busy && !drawing;
            hint.Visibility=inset?Visibility.Collapsed:Visibility.Visible;
            hint.Text=!settings.FollowMouse ? "Click a pane to choose a source. Drag to swap." :
                route==null ? routeHint??"Waiting for a DisplayPort + USB-C split" :
                owner==false ? "Waiting for the USB hub to return" : route.Hint;
            hint.ToolTip=hint.Text;
            Get<TextBlock>("UsbHint").Text=settings.FollowMouse && route!=null ?
                (owner==true ? "On Windows" : owner==false ? "Away from PC" : "Checking hub") : "Manual handoff";
            if (settings.FollowMouse && interactive && panel is WindowsDdc && !followStopped) followTimer.Start();
            else followTimer.Stop();
        }
        internal static Area SavedInset(int[] saved,Area bounds)
        {
            if (saved==null || saved.Length!=6 || saved[0]!=bounds.Width || saved[1]!=bounds.Height ||
                saved[2]<0 || saved[3]<0 || saved[4]<48 || saved[5]<48 ||
                saved[4]>bounds.Width*0.70 || saved[5]>bounds.Height*0.70 ||
                saved[2]>bounds.Width-saved[4] || saved[3]>bounds.Height-saved[5]) return Area.Empty;
            return new Area(bounds.X+saved[2],bounds.Y+saved[3],saved[4],saved[5]);
        }
        private Area AwBounds()
        {
            var hardware=panel as WindowsDdc;
            if (hardware==null || String.IsNullOrEmpty(hardware.Screen)) return Area.Empty;
            var matches=Forms.Screen.AllScreens.Where(x=>String.Equals(x.DeviceName,hardware.Screen,StringComparison.OrdinalIgnoreCase)).ToArray();
            return matches.Length==1 ? matches[0].Bounds : Area.Empty;
        }
        private void ResetRoute()
        {
            Interlocked.Increment(ref followRevision);
            crossing.Reset(followClock.ElapsedMilliseconds,1100);
            refreshAfter=0;
            route=null; routeHint=null;
            if (last==null || !settings.FollowMouse) return;
            routeHint=UsbHandoff.Blocked(last,panel.Supported);
            if (routeHint!=null) return;
            monitorBounds=AwBounds();
            if (monitorBounds.IsEmpty) {routeHint="Refresh to locate the AW39";return;}
            var inset=SavedInset(last.Mode==Layout.SmallInset ? settings.SmallMacInset : settings.LargeMacInset,monitorBounds);
            route=PointerEdge.For(last,inset);
            if (route==null) routeHint="DisplayPort and USB-C need a shared edge";
        }
        private void MarkInset()
        {
            if (busy || Modal || drawing || last==null || !last.Mode.IsInset() || last.Main!=Port.DisplayPort ||
                last.Input(1)!=Port.USBC || !interactive) return;
            Area bounds=AwBounds();
            if (bounds.IsEmpty) {Note("Refresh the monitor before marking the Mac picture.",true);return;}
            drawing=true;
            int revision=Volatile.Read(ref followRevision);
            try {
                using (var overlay=new InsetGuide(bounds)) {
                    if (overlay.ShowDialog(new FormsWindow(hwnd))!=Forms.DialogResult.OK) return;
                    if (revision!=Volatile.Read(ref followRevision) || !bounds.Equals(AwBounds())) {
                        Note("The screen changed. Refresh and outline the Mac again.",true);return;
                    }
                    var box=overlay.Outline;
                    var saved=new[]{bounds.Width,bounds.Height,box.X,box.Y,box.Width,box.Height};
                    if (SavedInset(saved,bounds).IsEmpty) { Note("Outline just the small Mac picture.",true);return; }
                    if (last.Mode==Layout.SmallInset) settings.SmallMacInset=saved; else settings.LargeMacInset=saved;
                    if (Persist()) Note("Mac picture marked. Redraw it after moving the inset. Follow mouse uses this region only at this size.");
                }
            } finally { drawing=false;ResetRoute();UpdateFollow(); }
        }
        private sealed class FormsWindow : Forms.IWin32Window
        {
            public IntPtr Handle {get;private set;}
            public FormsWindow(IntPtr handle) {Handle=handle;}
        }
        private void FollowTick()
        {
            long now=followClock.ElapsedMilliseconds;
            if (followStopped || !settings.FollowMouse || sessionAway || sleeping || busy || quitting || Modal || trial!=null || drawing || picking) {
                crossing.Reset(now,1200);return;
            }
            if (refreshAfter>0) {
                if (now>=refreshAfter) {refreshAfter=0;Refresh(false);}
                return;
            }
            if (route==null) return;
            if (now>=nextHubCheck) {
                nextHubCheck=now+400;
                bool? here=probeHub();
                if (here==null) {presentReads=0;crossing.Reset(now,1200);return;}
                if (here==true && owner==false && ++presentReads<2) return;
                presentReads=0;
                if (here!=owner) {
                    bool received=owner==false && here==true;
                    owner=here;
                    crossing.Reset(now,1500);
                    UpdateFollow();
                    if (received) {
                        // Only move the local cursor on a confirmed new arrival,
                        // never when enabling the feature or changing settings.
                        var edge=route;
                        var bounds=monitorBounds;
                        var expected=last;
                        int ticket=Volatile.Read(ref followRevision);
                        VerifyArrival(expected,edge,bounds,ticket);
                        return;
                    }
                }
            }
            if (owner!=true) return;
            PixelPoint point;
            if (!GetCursorPos(out point)) {crossing.Reset(now,1300);return;}
            if (!crossing.Sample(route,monitorBounds,point,now,heldKeys() || !PointerVisible())) return;
            var path=route;var screen=monitorBounds;
            int revision=Volatile.Read(ref followRevision);
            RunUsb(last,delegate {
                PixelPoint cursor;
                return !sessionAway && !sleeping && revision==Volatile.Read(ref followRevision) && !heldKeys() && PointerVisible() &&
                    GetCursorPos(out cursor) && path.AtBorder(cursor,screen);
            });
        }
        private async void VerifyArrival(PanelState expected,PointerEdge edge,Area bounds,int ticket)
        {
            busy=true;
            try {
                var current=await System.Threading.Tasks.Task.Run(()=>engine.Status());
                bool canMove=current.Matches(expected) && ticket==Volatile.Read(ref followRevision) &&
                    settings.FollowMouse && !sessionAway && !sleeping && !quitting && bounds.Equals(AwBounds()) && probeHub()==true && !heldKeys();
                State(current);
                if (canMove) {
                    var p=edge.Landing(bounds);
                    SetCursorPos(p.X,p.Y);
                    Note("Mouse and keyboard are on Windows. The layout is unchanged.");
                }
            } catch (Exception e) {State(null);Note(e.Message,true);}
            finally {End();}
        }
    }
}
