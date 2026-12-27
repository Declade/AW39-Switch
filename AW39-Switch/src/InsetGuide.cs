using System;
using System.Drawing;
using System.Windows.Forms;

namespace AwSwitch
{
    // A translucent local guide. No screenshot is taken. The AW39 composites
    // the real inset after Windows renders, so the user marks its outside edge.
    internal sealed class InsetGuide : Form
    {
        private Point origin;
        private bool moving;
        internal Rectangle Outline {get;private set;}
        internal InsetGuide(Rectangle bounds)
        {
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            BackColor=Color.FromArgb(8,15,22);
            Bounds=bounds;TopMost=true;DoubleBuffered=true;
            Cursor=Cursors.Cross;Opacity=.63;
            Text="Outline Mac picture";
            KeyPreview=true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            using(var face=new Font("Segoe UI",16,FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics,"Drag just outside two opposite corners of the Mac picture.    Esc to cancel.",
                    face,ClientRectangle,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            if (moving) {
                using(var pen=new Pen(Color.Aquamarine,6)) e.Graphics.DrawRectangle(pen,Outline);
            }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Escape) DialogResult=DialogResult.Cancel;
            base.OnKeyDown(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left) {DialogResult=DialogResult.Cancel;return;}
            origin=e.Location;moving=true;Capture=true;Outline=Rectangle.Empty;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!moving) return;
            Outline=Rectangle.Intersect(ClientRectangle,Rectangle.FromLTRB(
                Math.Min(origin.X,e.X),Math.Min(origin.Y,e.Y),Math.Max(origin.X,e.X),Math.Max(origin.Y,e.Y)));
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!moving) return;
            OnMouseMove(e);moving=false;Capture=false;
            DialogResult=DialogResult.OK;
        }
    }
}
