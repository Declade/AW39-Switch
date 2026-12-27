using System;
using System.Drawing;

namespace AwSwitch
{
    // Windows only sees its own part of the panel. Convert the physical layout
    // into the part of this desktop that actually touches the USB-C computer.
    internal enum BorderSide { None, Left, Right, Top, Bottom, Inset }
    internal sealed class PointerEdge
    {
        internal readonly BorderSide Side;
        internal readonly double Start, End;
        internal readonly Rectangle Inset;
        private PointerEdge(BorderSide side,double start,double end,Rectangle inset)
        {
            Side=side; Start=start; End=end; Inset=inset;
        }
        private static Rectangle Cell(Layout mode,int index)
        {
            // Twelve units divide exactly into halves and thirds.
            if (mode==Layout.StackRight || mode==Layout.StackLeft) {
                bool right=mode==Layout.StackRight;
                if (index==0) return new Rectangle(right?0:6,0,6,12);
                return new Rectangle(right?6:0,(index==1)==right?0:6,6,6);
            }
            if (mode==Layout.Columns) return new Rectangle(index*4,0,4,12);
            int split=mode==Layout.WideLeft ? 9 : mode==Layout.WideRight ? 3 : 6;
            return index==0 ? new Rectangle(0,0,split,12) : new Rectangle(split,0,12-split,12);
        }
        internal static PointerEdge For(PanelState state, Rectangle inset)
        {
            if (state==null || state.Mode==Layout.Single || !state.Includes(Port.DisplayPort) || !state.Includes(Port.USBC)) return null;
            if (state.Mode.IsInset()) {
                return state.Main==Port.DisplayPort && inset.Width>=48 && inset.Height>=48 ?
                    new PointerEdge(BorderSide.Inset,0,1,inset) : null;
            }
            Rectangle pc=Rectangle.Empty, mac=Rectangle.Empty;
            for (int i=0;i<state.Mode.Count();i++) {
                if (state.Input(i)==Port.DisplayPort) pc=Cell(state.Mode,i);
                if (state.Input(i)==Port.USBC) mac=Cell(state.Mode,i);
            }
            int top=Math.Max(pc.Top,mac.Top), bottom=Math.Min(pc.Bottom,mac.Bottom);
            if (top<bottom && (pc.Left==mac.Right || pc.Right==mac.Left))
                return new PointerEdge(pc.Left==mac.Right ? BorderSide.Left : BorderSide.Right,
                    (top-pc.Top)/(double)pc.Height,(bottom-pc.Top)/(double)pc.Height,Rectangle.Empty);
            int left=Math.Max(pc.Left,mac.Left),right=Math.Min(pc.Right,mac.Right);
            if (left<right && (pc.Top==mac.Bottom || pc.Bottom==mac.Top))
                return new PointerEdge(pc.Top==mac.Bottom ? BorderSide.Top : BorderSide.Bottom,
                    (left-pc.Left)/(double)pc.Width,(right-pc.Left)/(double)pc.Width,Rectangle.Empty);
            return null;
        }
        private bool Horizontal {get {return Side==BorderSide.Top || Side==BorderSide.Bottom;}}
        private int Distance(Point cursor,Rectangle screen)
        {
            switch(Side) {
                case BorderSide.Left: return cursor.X-screen.Left;
                case BorderSide.Right: return screen.Right-1-cursor.X;
                case BorderSide.Top: return cursor.Y-screen.Top;
                case BorderSide.Bottom: return screen.Bottom-1-cursor.Y;
                default: return Int32.MaxValue;
            }
        }
        internal bool Inside(Point cursor,Rectangle screen)
        {
            if (!screen.Contains(cursor)) return false;
            if (Side==BorderSide.Inset) return !Rectangle.Inflate(Inset,24,24).Contains(cursor);
            return Distance(cursor,screen)>=36;
        }
        private double Along(Point p,Rectangle screen)
        {
            return Horizontal?(p.X-screen.Left)/(double)screen.Width:(p.Y-screen.Top)/(double)screen.Height;
        }
        private bool InLane(double along)
        {
            double margin=(End-Start)*0.1;
            return along>=Start+margin && along<End-margin;
        }
        internal bool AtBorder(Point cursor,Rectangle screen)
        {
            if (Side==BorderSide.Inset)
                return screen.Contains(cursor) && Rectangle.Inflate(Inset,-6,-6).Contains(cursor);
            // A fast crossing can span the whole adjacent display during DDC.
            // CrossedFrom verifies the actual point of entry, not its depth.
            return Distance(cursor,screen)<=1 && InLane(Along(cursor,screen));
        }
        internal bool CrossedFrom(Point from,Point to,Rectangle screen)
        {
            if (!screen.Contains(from) || !AtBorder(to,screen)) return false;
            if (Side==BorderSide.Inset) return !AtBorder(from,screen);
            int before=Distance(from,screen), after=Distance(to,screen);
            if (before<=1) return false;
            double f=before/(double)(before-Math.Min(after,0));
            return InLane(Along(from,screen)+(Along(to,screen)-Along(from,screen))*f);
        }
        internal bool MaySend(Point cursor, Rectangle screen,long age,bool blocked)
        {
            return !blocked && age>=0 && age<=1200 && AtBorder(cursor,screen);
        }
        internal Point Landing(Rectangle screen)
        {
            int x=screen.Left+(int)(screen.Width*(Start+End)/2);
            int y=screen.Top+(int)(screen.Height*(Start+End)/2);
            int depth=Math.Min(160,Math.Max(48,(Horizontal?screen.Height:screen.Width)/12));
            switch (Side) {
                case BorderSide.Left: x=screen.Left+depth; break;
                case BorderSide.Right: x=screen.Right-1-depth; break;
                case BorderSide.Top: y=screen.Top+depth; break;
                case BorderSide.Bottom: y=screen.Bottom-1-depth; break;
                case BorderSide.Inset:
                    x=Inset.Left+Inset.Width/2; y=Inset.Top+Inset.Height/2;
                    if (Inset.Left-screen.Left > screen.Right-Inset.Right) x=Inset.Left-65;
                    else x=Inset.Right+64;
                    break;
            }
            return new Point(Math.Min(screen.Right-1,Math.Max(screen.Left,x)),Math.Min(screen.Bottom-1,Math.Max(screen.Top,y)));
        }
        internal string Hint {
            get {
                if (Side==BorderSide.Inset) return "Move into the outlined Mac picture";
                string section=End==.5 ? "upper " : Start==.5 ? "lower " : "";
                return "Move across the "+section+Side.ToString().ToLowerInvariant()+" edge to the Mac";
            }
        }
    }

    // Only a new approach from inside the owned pane may start a handoff.
    // A held cursor, drags and a fresh USB connection cannot bounce it back.
    internal sealed class Crossing
    {
        private bool armed;
        private Point previous;
        private long readyAfter;
        private long lastTime=-1;
        internal void Reset(long now,int quiet)
        {
            armed=false;readyAfter=Math.Max(readyAfter,now+quiet);
        }
        internal bool Sample(PointerEdge edge,Rectangle bounds,Point point,long now,bool blocked)
        {
            if (lastTime>=0 && (now<lastTime || now-lastTime>300)) Reset(now,0);
            lastTime=now;
            if (blocked || edge==null || bounds.Width<160 || bounds.Height<160) { Reset(now,0); return false; }
            if (now<readyAfter) return false;
            // Begin the read-only monitor check immediately. The live cursor,
            // keys, layout and hub are checked again before the only USB write.
            bool crossing=armed && edge.CrossedFrom(previous,point,bounds);
            previous=point;
            if (crossing) {Reset(now,320);return true;}
            if (!bounds.Contains(point)) armed=false;
            else if (edge.Inside(point,bounds)) armed=true;
            return false;
        }
    }
}
