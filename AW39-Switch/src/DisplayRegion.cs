using System;
using System.Drawing;
using System.Windows;
using Forms=System.Windows.Forms;
using ScreenRect=System.Drawing.Rectangle;

namespace AwSwitch
{
    internal static class DisplayRegion
    {
        internal static ScreenRect Map(ScreenRect bounds,Int32Rect crop,int frameWidth,int frameHeight)
        {
            if (frameWidth<=0 || frameHeight<=0 || crop.IsEmpty) return ScreenRect.Empty;
            return ScreenRect.FromLTRB(
                bounds.Left+(int)Math.Floor(crop.X*bounds.Width/(double)frameWidth),
                bounds.Top+(int)Math.Floor(crop.Y*bounds.Height/(double)frameHeight),
                bounds.Left+(int)Math.Ceiling((crop.X+crop.Width)*bounds.Width/(double)frameWidth),
                bounds.Top+(int)Math.Ceiling((crop.Y+crop.Height)*bounds.Height/(double)frameHeight));
        }

        // Fit a 16:9 client area plus its Windows chrome. In split mode the
        // largest free region is often above or below the selected area.
        internal static ScreenRect Place(ScreenRect work,ScreenRect avoid,int dpi)
        {
            int dx=(16*dpi+95)/96,dy=(39*dpi+95)/96;
            var busy=ScreenRect.Intersect(work,avoid);
            var choices=busy.IsEmpty?new[]{work}:new[]{
                ScreenRect.FromLTRB(work.Left,work.Top,busy.Left,work.Bottom),
                ScreenRect.FromLTRB(busy.Right,work.Top,work.Right,work.Bottom),
                ScreenRect.FromLTRB(work.Left,work.Top,work.Right,busy.Top),
                ScreenRect.FromLTRB(work.Left,busy.Bottom,work.Right,work.Bottom)
            };
            ScreenRect best=ScreenRect.Empty;
            int units=0;
            foreach (ScreenRect free in choices) {
                int n=Math.Min(120,Math.Min((free.Width-dx-28)/16,(free.Height-dy-28)/9));
                if (n<=units || 16*n+dx<320*dpi/96 || 9*n+dy<216*dpi/96) continue;
                int width=16*n+dx,height=9*n+dy;
                best=new ScreenRect(free.Left+(free.Width-width)/2,free.Top+(free.Height-height)/2,width,height);
                units=n;
            }
            return best;
        }
    }

    // Only the hollow ring is a window. The desktop under the ring remains
    // clickable. Never show it if the OS could not exclude it from capture.
    internal sealed class FrameGuide : Forms.Form
    {
        private ScreenRect last;
        private int lastLine;
        internal FrameGuide()
        {
            AutoScaleMode=Forms.AutoScaleMode.None;
            FormBorderStyle=Forms.FormBorderStyle.None;
            StartPosition=Forms.FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            Opacity=.96;
            Text="AW39 region guide";
            BackColor=Color.FromArgb(58,219,192);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override Forms.CreateParams CreateParams {
            get {
                var cp=base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
                cp.ExStyle|=0x08000000|0x80|0x20;
                return cp;
            }
        }
        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg==0x84) { m.Result=(IntPtr)(-1); return; } // HTTRANSPARENT
            base.WndProc(ref m);
        }
        internal bool Position(ScreenRect bounds,int line,bool paused)
        {
            if (bounds.Width<=line*2 || bounds.Height<=line*2) { Hide();return false; }
            if (last!=bounds || lastLine!=line) {
                last=bounds; lastLine=line;
                var outer=new ScreenRect(0,0,bounds.Width,bounds.Height);
                var ring=new Region(outer);
                outer.Inflate(-line,-line);
                ring.Exclude(outer);
                Region=ring;
                Bounds=bounds;
            }
            BackColor=paused?Color.FromArgb(255,172,80):Color.FromArgb(58,219,192);
            if (Visible) return true;
            if (!WindowsCapture.SetPrivateControls(Handle,true)) return false;
            Show();
            return true;
        }
    }
}
