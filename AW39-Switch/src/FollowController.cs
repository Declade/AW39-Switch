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
        private readonly DispatcherTimer followTimer=new DispatcherTimer(DispatcherPriority.Input) { Interval=TimeSpan.FromMilliseconds(15) };
        private long nextHubCheck,refreshAfter;
        private int followRevision;
        private bool? owner;
        private int reconnectReads;
        private bool drawing, followStopped;
        private volatile bool sessionAway, sleeping;
        private Area monitorBounds;
        private PointerEdge route;
        private FollowNotice notice;
        private string routeHint;
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorDescription info);
        private delegate bool PointReader(out PixelPoint point);
        private PointReader readPointer=GetCursorPos;
        private Func<int,int,bool> placePointer=SetCursorPos;
        private Func<bool> pointerShown=PointerVisible;
        private Func<Area> followBounds;
        [StructLayout(LayoutKind.Sequential)]
        private struct CursorDescription { public int size,flags; public IntPtr cursor; public PixelPoint point; }

        private static bool PointerVisible()
        {
            var info=new CursorDescription {size=Marshal.SizeOf(typeof(CursorDescription))};
            return GetCursorInfo(ref info) && info.flags==1;
        }
        private void SetupFollow()
        {
            followBounds=AwBounds;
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
            owner=null;reconnectReads=0;nextHubCheck=0;
            ResetRoute();
            UpdateFollow();UpdateTray();
            if (enabled) {
                Note("Enable Follow mouse on the Mac too. Use the middle of the divider to switch. Use the ends to reach your other display. Keep drives off the monitor hub.");
                if (interactive && panel is WindowsDdc) refreshAfter=followClock.ElapsedMilliseconds+1;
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
            if (notice!=null) {notice.Dispose();notice=null;}
        }
        private void ShowFollowNotice(bool local,string warning=null)
        {
            if (!interactive || !(panel is WindowsDdc) || !settings.FollowMouse || route==null ||
                quitting || sleeping || sessionAway || capture!=null || audience!=null || picking || drawing) return;
            try {
                if (notice==null) notice=new FollowNotice();
                notice.Present(monitorBounds,local,warning);
            } catch (Exception) {
                // A failed visual acknowledgement must never repeat or undo USB.
                if (notice!=null) {notice.Dispose();notice=null;}
            }
        }
        private void FollowDisplayChanged()
        {
            Interlocked.Increment(ref followRevision);
            if (window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(new Action(delegate {
                if (notice!=null) notice.Dismiss();
                if (!settings.FollowMouse || followStopped) return;
                reconnectReads=0;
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
            if (settings.FollowMouse && interactive && panel is WindowsDdc && !followStopped) {
                followTimer.Interval=TimeSpan.FromMilliseconds(route!=null && owner==true ? 15 : 80);
                followTimer.Start();
            }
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
            crossing.Reset(followClock.ElapsedMilliseconds,320);
            refreshAfter=0;
            route=null; routeHint=null;
            if (!settings.FollowMouse) return;
            if (last==null) {
                if (reconnectReads<3 && interactive && panel is WindowsDdc) {
                    refreshAfter=followClock.ElapsedMilliseconds+800*(1<<reconnectReads++);
                    routeHint="Rechecking the monitor connection";
                } else routeHint="Refresh to check the monitor";
                return;
            }
            reconnectReads=0;
            routeHint=UsbHandoff.Blocked(last,panel.Supported);
            if (routeHint!=null) return;
            monitorBounds=followBounds();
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
                crossing.Reset(now,320);return;
            }
            if (refreshAfter>0) {
                if (now>=refreshAfter) {refreshAfter=0;Refresh(false,true);}
                return;
            }
            if (route==null) return;
            if (now>=nextHubCheck) {
                nextHubCheck=now+(owner==true ? 350 : 75);
                bool? here=probeHub();
                if (here==null) {crossing.Reset(now,320);return;}
                if (here!=owner) {
                    bool received=owner==false && here==true;
                    crossing.Reset(now,320);
                    if (received) {
                        // Verify the layout while waiting for the second USB
                        // sample, instead of delaying the check by another poll.
                        VerifyArrival(last,route,monitorBounds,Volatile.Read(ref followRevision));
                        return;
                    }
                    owner=here;
                    nextHubCheck=now+75;
                    UpdateFollow();
                }
            }
            if (owner!=true) return;
            PixelPoint point;
            if (!readPointer(out point)) {crossing.Reset(now,320);return;}
            if (!crossing.Sample(route,monitorBounds,point,now,heldKeys() || !pointerShown())) return;
            var path=route;var screen=monitorBounds;
            int revision=Volatile.Read(ref followRevision);
            RunUsb(last,delegate {
                PixelPoint cursor;
                return !sessionAway && !sleeping && !quitting && revision==Volatile.Read(ref followRevision) &&
                    readPointer(out cursor) && path.MaySend(cursor,screen,followClock.ElapsedMilliseconds-now,heldKeys() || !pointerShown());
            });
        }
        private void ObserveTransfer(UsbHandoff.Result result,bool automatic)
        {
            if (!settings.FollowMouse || !result.Verified || !result.Local.HasValue) return;
            nextHubCheck=0;
            if (result.Local.Value) return; // Normal arrival verification also covers manual returns.
            owner=false;
            // Park the inactive pointer back on the AW39 if it ran onto the
            // ASUS during the transfer. It's then in place before USB returns.
            PixelPoint p;
            if (automatic && route!=null &&
                !quitting && !sessionAway && !sleeping && !heldKeys() && probeHub()==false &&
                monitorBounds.Equals(followBounds()) && readPointer(out p) && !monitorBounds.Contains(p) &&
                route.AtBorder(p,monitorBounds)) {
                var target=route.Landing(monitorBounds);
                placePointer(target.X,target.Y);
            }
        }
        private async void VerifyArrival(PanelState expected,PointerEdge edge,Area bounds,int ticket)
        {
            busy=true;
            PixelPoint start;
            bool hadPoint=readPointer(out start);
            try {
                var current=await System.Threading.Tasks.Task.Run(()=>engine.Status());
                bool here=probeHub()==true;
                PixelPoint cursor;
                bool alreadyMoving=hadPoint && readPointer(out cursor) && edge.Inside(cursor,bounds) &&
                    (Math.Abs(cursor.X-start.X)>8 || Math.Abs(cursor.Y-start.Y)>8);
                bool sameScreen=current.Matches(expected) && ticket==Volatile.Read(ref followRevision) && bounds.Equals(followBounds());
                bool canMove=sameScreen && settings.FollowMouse && !sessionAway && !sleeping && !quitting &&
                    here && !heldKeys() && !alreadyMoving;
                owner=here;
                nextHubCheck=0;
                State(current);
                if (canMove) {
                    var p=edge.Landing(bounds);
                    if (!placePointer(p.X,p.Y)) { Note("Hub connected. Move the pointer onto the AW39.",true);return; }
                }
                if (here) {
                    if (sameScreen) ShowFollowNotice(true);
                    Note(describeHub());
                }
            } catch (Exception e) {State(null);Note(e.Message,true);}
            finally {End();}
        }
    }
}
