using System;
using System.Windows;

namespace AwSwitch
{
    internal sealed class Framing
    {
        public int Width, Height;
        public Int32Rect Draft, Published;
        public readonly Int32Rect[] Slots=new Int32Rect[3];
        public bool Output, Paused, Editing;
        public bool Ready { get { return Width>0 && Height>0; } }
        public bool Visible { get { return Ready && Output && !Paused; } }
        public Int32Rect Whole { get { return new Int32Rect(0,0,Width,Height); } }
        public double Gain { get { return Ready ? Math.Max(Width,Height*16.0/9)/Math.Max(Draft.Width,Draft.Height*16.0/9) : 1; } }

        public void Clear()
        {
            Width=Height=0; Draft=Published=Int32Rect.Empty; Editing=false;
            Paused=Output;
            Array.Clear(Slots,0,Slots.Length);
        }
        public void Reset(int width,int height,bool fit)
        {
            Clear();
            Width=width; Height=height;
            Draft=fit ? Whole : At(width/2.0,height/2.0,width>=2400 && height>=900 ? 1600 : 1280);
            Published=Draft;
        }
        private int Units(double pixels,int max)
        {
            return Math.Min(max,Math.Max(20,(int)Math.Round(pixels/16.0)));
        }
        public Int32Rect At(double x,double y,double width)
        {
            int n=Units(width,Math.Min(Width/16,Height/9));
            if (n<1) return Whole;
            int w=n*16,h=n*9;
            return new Int32Rect(
                (int)Math.Max(0,Math.Min(Width-w,Math.Round(x-w/2.0))),
                (int)Math.Max(0,Math.Min(Height-h,Math.Round(y-h/2.0))),w,h);
        }
        public Int32Rect Corner(Point anchor,Point cursor,int sx,int sy)
        {
            int ax=(int)anchor.X,ay=(int)anchor.Y;
            int max=Math.Min((sx>0?Width-ax:ax)/16,(sy>0?Height-ay:ay)/9);
            double units=((cursor.X-ax)*sx*16+(cursor.Y-ay)*sy*9)/(16*16+9*9);
            int n=Units(units*16,max);
            if (n<1) return Draft;
            return new Int32Rect(ax+(sx<0?-n*16:0),ay+(sy<0?-n*9:0),n*16,n*9);
        }
        public Point Mid { get { return new Point(Draft.X+Draft.Width/2.0,Draft.Y+Draft.Height/2.0); } }
        public void Edit(Int32Rect next,bool commit)
        {
            if (!Ready || next.IsEmpty || next.Width<=0 || next.Height<=0 || next.X<0 || next.Y<0 ||
                next.X+next.Width>Width || next.Y+next.Height>Height) return;
            Draft=next;
            Editing=!commit;
            if (commit && !Paused) Published=Draft;
        }
        public void Show()
        {
            if (!Ready || Editing) return;
            Published=Draft; Output=true; Paused=false;
        }
        public void Hide() { if (Output) Paused=true; }
        public void Close() { Output=false; Paused=false; Published=Draft; }
    }
}
