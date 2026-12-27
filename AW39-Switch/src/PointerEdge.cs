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
        internal bool AtBorder(Point cursor,Rectangle screen)
        {
            if (Side==BorderSide.Inset)
                return screen.Contains(cursor) && Rectangle.Inflate(Inset,-6,-6).Contains(cursor);
            // The ASUS is to the left of the Windows half in the OS, so the
            // cursor may already be on the ASUS by the next timer tick.
            int distance=Distance(cursor,screen);
            if (distance>3 || distance < -480) return false;
            double along=Horizontal?(cursor.X-screen.Left)/(double)screen.Width:(cursor.Y-screen.Top)/(double)screen.Height;
            double margin=(End-Start)*0.1;
            return along>=Start+margin && along<End-margin;
        }
        internal Point Landing(Rectangle screen)
        {
            int x=screen.Left+(int)(screen.Width*(Start+End)/2);
            int y=screen.Top+(int)(screen.Height*(Start+End)/2);
            switch (Side) {
                case BorderSide.Left: x=screen.Left+64; break;
                case BorderSide.Right: x=screen.Right-65; break;
                case BorderSide.Top: y=screen.Top+64; break;
                case BorderSide.Bottom: y=screen.Bottom-65; break;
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
        private bool armed,previousInPane;
        private long entered=-1,readyAfter;
        private long lastTime=-1;
        internal void Reset(long now,int quiet)
        {
            armed=false;previousInPane=false;entered=-1;readyAfter=Math.Max(readyAfter,now+quiet);
        }
        internal bool Sample(PointerEdge edge,Rectangle bounds,Point point,long now,bool blocked)
        {
            if (lastTime>=0 && (now<lastTime || now-lastTime>300)) Reset(now,0);
            lastTime=now;
            if (blocked || edge==null || bounds.Width<160 || bounds.Height<160) { Reset(now,0); return false; }
            if (now<readyAfter) return false;
            if (edge.Inside(point,bounds)) {
                armed=true;previousInPane=true;entered=-1;return false;
            }
            if (!edge.AtBorder(point,bounds)) {
                if (!bounds.Contains(point)) armed=false;
                previousInPane=bounds.Contains(point);entered=-1;return false;
            }
            if (!armed || (entered<0 && !previousInPane)) return false;
            if (entered<0) entered=now;
            if (now-entered<160) return false;
            Reset(now,1500);
            return true;
        }
    }
}
