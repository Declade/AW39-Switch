using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AwSwitch
{
    // A short, click-through acknowledgement on this computer's AW39 pane.
    // It never takes keyboard focus and never represents a remote confirmation.
    internal sealed class FollowNotice : Form
    {
        private readonly Timer timer=new Timer();
        private string label;
        private bool arrived;
        internal FollowNotice()
        {
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            DoubleBuffered=true;
            BackColor=TransparencyKey=Color.Fuchsia;
            timer.Tick+=delegate {Dismiss();};
        }
        protected override bool ShowWithoutActivation { get {return true;} }
        protected override CreateParams CreateParams {
            get {
                var p=base.CreateParams;
                p.ExStyle|=0x08000000|0x80|0x20|0x80000; // no activate, tool, transparent, layered
                return p;
            }
        }
        internal static Rectangle Position(Rectangle pane)
        {
            int h=Math.Min(64,Math.Max(36,pane.Height/36));
            int w=Math.Min(pane.Width-16,h*5);
            return new Rectangle(pane.Left+(pane.Width-w)/2,pane.Top+h,w,h);
        }
        internal void Present(Rectangle pane,bool local,string warning=null)
        {
            if (pane.Height<160 || pane.Width<220) return;
            timer.Stop();
            arrived=local;
            label=warning??(local ? "USB on Windows" : "Switching to Mac…");
            Bounds=Position(pane);
            if (!WindowsCapture.SetPrivateControls(Handle,true)) {Dismiss();return;}
            if (!Visible) Show();
            Invalidate();
            timer.Interval=local ? 950 : 3200;
            timer.Start();
        }
        internal void Dismiss() { timer.Stop(); Hide(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            int h=ClientSize.Height,w=ClientSize.Width,d=h-2;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using (var shape=new GraphicsPath())
            using (var fill=new SolidBrush(Color.FromArgb(21,27,36)))
            using (var accent=new SolidBrush(arrived ? Color.FromArgb(119,228,209) : Color.FromArgb(255,205,127)))
            using (var font=new Font("Segoe UI",h*.34f,FontStyle.Bold,GraphicsUnit.Pixel)) {
                shape.AddArc(1,1,d,d,90,180);
                shape.AddArc(w-d-1,1,d,d,270,180);
                shape.CloseFigure();
                e.Graphics.FillPath(fill,shape);
                e.Graphics.FillEllipse(accent,h*.4f,h*.39f,h*.22f,h*.22f);
                TextRenderer.DrawText(e.Graphics,label,font,new Rectangle(h*3/4,0,w-h,h),
                    Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
