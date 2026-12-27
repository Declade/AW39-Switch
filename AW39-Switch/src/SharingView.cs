using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private Rect stageImage;
        private Int32Rect original;
        private Point anchor;
        private int sx,sy;
        private bool dragging;

        private void ShareState()
        {
            if (!shareInitialized || ending) return;
            bool available=frame.Ready;
            bool open=audience!=null;
            bool visible=frame.Visible;
            bool whole=frame.Draft==frame.Whole;
            Get<TextBlock>("SourceInfo").Text= picking?"Choose one window or display in Windows…" :
                (demo?"Demo  ·  No screen capture":capture==null?"No active source":(windowSource?"Application window":"Display region"))+
                (available ? "  ·  "+frame.Width+" × "+frame.Height : "");
            Get<TextBlock>("FrameLabel").Text=available ? (whole?"Fit all  ·  ":"")+frame.Draft.Width+" × "+frame.Draft.Height : "";
            Get<TextBlock>("DragHint").Text=!available ? "Choose a source to start framing." :
                frame.Editing?"Release to apply. Press Escape to cancel." :
                whole?"Click in the preview to select a 16:9 region.":"Drag the frame or resize a corner. Use arrows to fine-tune.";
            Get<TextBlock>("AudienceTitle").Text=frame.Paused||frame.Editing?"Next view":"Audience preview";
            Get<TextBlock>("AudienceState").Text=visible?"Visible":open?"Hidden":"Private";
            Get<TextBlock>("AudienceState").Foreground=visible?Accent:open?Warn:Muted;
            Get<TextBlock>("EmptyShare").Visibility=available?Visibility.Collapsed:Visibility.Visible;
            Get<TextBlock>("Gain").Text=!available?"Choose a source to preview.":
                whole?"The entire source fits without stretching.":frame.Gain<1.005?"16:9 frame at full width.":
                frame.Gain.ToString("0.##")+"× larger than fitting the whole source.";
            Get<Button>("ChooseSource").IsEnabled=!picking && !busy;
            Get<Button>("StopShare").IsEnabled=open || capture!=null || picking || !demo;
            Get<Button>("Present").IsEnabled=visible || (available && !picking && !busy && !frame.Editing);
            Get<Button>("Present").Content=visible?"Hide audience view":open?"Show audience view":
                demo?"Open demo window":"Open audience window";
            Get<Button>("Front").IsEnabled=Get<Button>("EndAudience").IsEnabled=open;
            Get<Button>("CenterCrop").IsEnabled=available && !whole;
            Get<TextBlock>("SharingShortcut").Text=(blankKey?"Ctrl + Alt + B   Hide or show":"Alt-click a saved view to replace it.")+
                (focusKey?"\nCtrl + Alt + F   Center on pointer":"");
            var list=Get<UniformGrid>("Sizes");
            for(int i=0;i<4;i++) {
                var b=(Button)list.Children[i];
                int w=sizes[i];
                b.IsEnabled=available && w<=frame.Width && w*9/16<=frame.Height;
                StyleChoice(b,available && (w==0?whole:!whole && frame.Draft.Width==w),true);
            }
            for(int i=0;i<3;i++) {
                var b=Get<Button>("View"+(i+1));
                bool set=!frame.Slots[i].IsEmpty;
                b.IsEnabled=available;
                b.Content=(set?"View ":"+  ")+(i+1);
                b.ToolTip=set?"Click to recall. Alt-click to replace this view.":"Save the current frame to this slot.";
                Accessible(b,(set?"Recall":"Save")+" view "+(i+1));
                StyleChoice(b,set && frame.Slots[i]==frame.Draft,true);
            }
            DrawFrame();
            SyncGuide();
        }

        private Rect FrameOnStage()
        {
            double k=stageImage.Width/frame.Width;
            var f=frame.Draft;
            return new Rect(stageImage.X+f.X*k,stageImage.Y+f.Y*k,f.Width*k,f.Height*k);
        }
        private void DrawFrame()
        {
            var stage=Get<Canvas>("Stage");
            var corners=Get<Canvas>("Corners");
            var outline=Get<Rectangle>("FrameOutline");
            corners.Children.Clear();
            if (!frame.Ready || stage.ActualWidth<1 || stage.ActualHeight<1) {
                outline.Visibility=Visibility.Collapsed;
                Get<Path>("Darken").Data=null;
                stageImage=Rect.Empty;
                return;
            }
            double k=Math.Min(stage.ActualWidth/frame.Width,stage.ActualHeight/frame.Height);
            double w=k*frame.Width,h=k*frame.Height;
            var src=Get<Image>("SourceImage");
            stageImage=new Rect((stage.ActualWidth-w)/2,(stage.ActualHeight-h)/2,w,h);
            src.Width=w; src.Height=h;
            Canvas.SetLeft(src,stageImage.Left); Canvas.SetTop(src,stageImage.Top);
            var f=FrameOnStage();
            Get<Path>("Darken").Data=new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(stageImage),new RectangleGeometry(f));
            outline.Visibility=Visibility.Visible;
            outline.Width=f.Width+2;
            outline.Height=f.Height+2;
            outline.Stroke=frame.Paused?Warn:Accent;
            Canvas.SetLeft(outline,f.X-1); Canvas.SetTop(outline,f.Y-1);
            if (frame.Draft==frame.Whole) return;
            for (int i=0;i<4;i++) {
                var handle=new Rectangle { Width=10,Height=10,RadiusX=2,RadiusY=2,Fill=White,Stroke=outline.Stroke,StrokeThickness=1.5 };
                Canvas.SetLeft(handle,((i&1)==0 ? f.Left : f.Right)-5);
                Canvas.SetTop(handle,((i&2)==0 ? f.Top : f.Bottom)-5);
                corners.Children.Add(handle);
            }
        }
        private Point SourcePoint(Point p)
        {
            double k=frame.Width/stageImage.Width;
            return new Point((p.X-stageImage.X)*k,(p.Y-stageImage.Y)*k);
        }
        private void StageEvents()
        {
            var surface=Get<Canvas>("Stage");
            surface.SizeChanged+=delegate { DrawFrame(); };
            surface.MouseLeftButtonDown+=(o,e)=>{
                if (!frame.Ready || stageImage.IsEmpty) return;
                surface.Focus();
                var at=e.GetPosition(surface);
                var displayRect=FrameOnStage();
                Point p=SourcePoint(at);
                original=frame.Draft;
                sx=Math.Abs(at.X-displayRect.Left)<10?-1:Math.Abs(at.X-displayRect.Right)<10?1:0;
                sy=Math.Abs(at.Y-displayRect.Top)<10?-1:Math.Abs(at.Y-displayRect.Bottom)<10?1:0;
                if (original==frame.Whole) sx=sy=0;
                if (sx!=0 && sy!=0) {
                    anchor=new Point(original.X+(sx<0?original.Width:0),original.Y+(sy<0?original.Height:0));
                } else {
                    if(!stageImage.Contains(at)) return;
                    sx=sy=0;
                    anchor=original!=frame.Whole && displayRect.Contains(at) ? new Point(p.X-frame.Mid.X,p.Y-frame.Mid.Y) : new Point();
                }
                dragging=surface.CaptureMouse();
                if (dragging) MoveFrame(p,false);
            };
            surface.MouseMove+=(o,e)=>{
                if (!frame.Ready || stageImage.IsEmpty) { surface.Cursor=Cursors.Arrow; return; }
                var at=e.GetPosition(surface);
                if (dragging) { MoveFrame(SourcePoint(at),false); return; }
                var r=FrameOnStage();
                bool x1=Math.Abs(at.X-r.Left)<10,x2=Math.Abs(at.X-r.Right)<10;
                bool y1=Math.Abs(at.Y-r.Top)<10,y2=Math.Abs(at.Y-r.Bottom)<10;
                surface.Cursor=frame.Draft==frame.Whole?Cursors.Cross:
                    (x1&&y1 || x2&&y2)?Cursors.SizeNWSE : (x1&&y2 || x2&&y1)?Cursors.SizeNESW :
                    r.Contains(at)?Cursors.SizeAll:Cursors.Cross;
            };
            surface.MouseLeftButtonUp+=(o,e)=>{
                if (!dragging || stageImage.IsEmpty) return;
                dragging=false;
                surface.ReleaseMouseCapture();
                MoveFrame(SourcePoint(e.GetPosition(surface)),true);
            };
            surface.LostMouseCapture+=delegate { if (dragging) CancelFrameDrag(); };
            surface.KeyDown+=(o,e)=>{
                if (dragging && e.Key==Key.Escape) { CancelFrameDrag(); e.Handled=true; return; }
                if (!frame.Ready || frame.Draft==frame.Whole || dragging) return;
                var center=frame.Mid;
                int step=(Keyboard.Modifiers & ModifierKeys.Shift)!=0?40:4;
                switch(e.Key) {
                    case Key.Left: center.X-=step; break;
                    case Key.Right: center.X+=step; break;
                    case Key.Up: center.Y-=step; break;
                    case Key.Down: center.Y+=step; break;
                    default: return;
                }
                EditFrame(frame.At(center.X,center.Y,frame.Draft.Width),true);
                e.Handled=true;
            };
        }
        private void CancelFrameDrag()
        {
            dragging=false;
            Get<Canvas>("Stage").ReleaseMouseCapture();
            if (frame.Ready) EditFrame(original,true);
        }
        private void MoveFrame(Point p,bool commit)
        {
            double w=original==frame.Whole?Math.Min(frame.Width*.8,1280):original.Width;
            var rect=sx!=0 ? frame.Corner(anchor,p,sx,sy) : frame.At(p.X-anchor.X,p.Y-anchor.Y,w);
            // Leave the last committed output on screen until the drag ends.
            if (rect!=frame.Draft || commit) EditFrame(rect,commit);
        }
    }
}
