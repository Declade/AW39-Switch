using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private static readonly Brush Accent = Ink("#77E4D1");
        private static readonly Brush Muted = Ink("#A8B5C5");
        private static readonly Brush White = Ink("#F1F4F7");
        private static readonly Brush Warn = Ink("#FFD29E");
        private static Brush Ink(string hex) { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex); }
        private static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static TextBlock Text(string content, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text = content, FontSize = size, Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }
        private static void Accessible(FrameworkElement element, string label)
        {
            AutomationProperties.SetName(element, label);
        }
        private static Rect[] Regions(Layout layout)
        {
            switch (layout) {
                case Layout.StackRight:
                    return new [] { new Rect(0,0,.5,1), new Rect(.5,0,.5,.5), new Rect(.5,.5,.5,.5) };
                case Layout.StackLeft:
                    return new [] { new Rect(.5,0,.5,1), new Rect(0,.5,.5,.5), new Rect(0,0,.5,.5) };
                case Layout.Columns:
                    return new [] { new Rect(0,0,1.0/3,1), new Rect(1.0/3,0,1.0/3,1), new Rect(2.0/3,0,1.0/3,1) };
                case Layout.SmallInset:
                    return new [] { new Rect(0,0,1,1), new Rect(.68,.05,.30,.34) };
                case Layout.LargeInset:
                    return new [] { new Rect(0,0,1,1), new Rect(.57,.05,.41,.44) };
                case Layout.Single: return new [] { new Rect(0,0,1,1) };
                default:
                    double left = layout == Layout.WideLeft ? .75 : layout == Layout.WideRight ? .25 : .5;
                    return new [] { new Rect(0,0,left,1), new Rect(left,0,1-left,1) };
            }
        }
        private static Canvas Mini(Layout mode, Brush ink, double w, double h)
        {
            var mini = new Canvas { Width = w, Height = h, VerticalAlignment = VerticalAlignment.Center };
            foreach (var r in Regions(mode)) {
                var cell = new Rectangle { Width = Math.Max(2, w*r.Width-2), Height = Math.Max(2, h*r.Height-2),
                    RadiusX = 1.5, RadiusY = 1.5, Stroke = ink, StrokeThickness = 1.3 };
                Canvas.SetLeft(cell, w*r.X+1);
                Canvas.SetTop(cell, h*r.Y+1);
                mini.Children.Add(cell);
            }
            return mini;
        }
        private static void StyleChoice(Button b, bool selected, bool outline)
        {
            b.Background = selected ? Ink("#1C3436") : (outline ? Ink("#191F28") : Brushes.Transparent);
            b.BorderBrush = selected ? Ink("#47817D") : (outline ? Ink("#343D49") : Brushes.Transparent);
            b.Foreground = selected ? Accent : White;
            b.Cursor = Cursors.Hand;
        }
        private void DrawPresets()
        {
            var list = Get<StackPanel>("PresetList");
            list.Children.Clear();
            for (int i=0; i<settings.Presets.Length; i++) {
                int slot = i;
                Profile p = drafts[i];
                var b = new Button { Height=57, Padding=new Thickness(9,5,6,5), Margin=new Thickness(0,0,0,3),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch, ToolTip=p.Name+"  ·  "+p.Layout.Label() };
                Accessible(b, "Edit preset " + (i+1) + ", " + p.Name);
                bool selected = index == i;
                StyleChoice(b, selected, false);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = Mini(p.Layout, selected ? Accent : Muted, 29, 20);
                icon.Margin = new Thickness(0,0,10,0);
                row.Children.Add(icon);
                var title = Text(p.Name,14,selected?Accent:White,true);
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                var keys = Text(ShortcutText(i+1),12,ShortcutColor(i+1));
                keys.Margin = new Thickness(0,4,0,0);
                row.Children.Add(new StackPanel { Width=131, VerticalAlignment=VerticalAlignment.Center, Children={title,keys} });
                b.Content = row;
                b.Click += delegate { Select(slot); };
                list.Children.Add(b);
            }
            Get<TextBlock>("FullHint").Text = ShortcutText(0);
            Get<TextBlock>("FullHint").Foreground = ShortcutColor(0);
        }

        private void DrawChoices()
        {
            var box = Get<UniformGrid>("Choices");
            box.Children.Clear();
            var options = new [] { Layout.StackRight, Layout.Columns, Layout.StackLeft,
                Draft.Layout.Count() == 2 ? Draft.Layout : Layout.Halves };
            for (int j=0; j<options.Length; j++) {
                Layout mode = options[j];
                bool menu = j == 3, selected = mode == Draft.Layout;
                string label = menu && !selected ? "Two inputs" : mode.Label();
                var b = new Button { Margin=new Thickness(4,0,4,0), Padding=new Thickness(4,4,4,4) };
                StyleChoice(b,selected,true);
                Accessible(b,label);
                var icon = Mini(mode,selected ? Accent : Muted,25,17);
                icon.Margin = new Thickness(0,1,8,0);
                var contents = new StackPanel { Orientation=Orientation.Horizontal, Children={icon,Text(label,13,selected ? Accent : White,true)} };
                if (menu) {
                    contents.Children.Add(Text("  ▾",13,Muted));
                    b.Click += delegate {
                        var choices = Layouts.Choices.Where(l => l.Count()==2).ToArray();
                        Options(b, choices.Select(l => l.Label()).ToArray(), Array.IndexOf(choices,Draft.Layout),
                            k => Choose(choices[k]));
                    };
                } else b.Click += delegate { Choose(mode); };
                b.Content = contents;
                box.Children.Add(b);
            }
        }
        private void Choose(Layout mode)
        {
            if (mode == Draft.Layout) return;
            Draft.Layout = mode;
            if (!Draft.Inputs.Take(mode.Count()).Contains(settings.Home)) Draft.Assign(0,settings.Home);
            Modified();
        }

        // All assignment gestures edit an in-memory draft. Hardware changes require an explicit action.
        private void Options(Button anchor, string[] items, int active, Action<int> select)
        {
            var menu = new Popup { PlacementTarget=anchor, Placement=PlacementMode.Bottom, StaysOpen=false,
                AllowsTransparency=true, PopupAnimation=PopupAnimation.None, VerticalOffset=3 };
            var list = new StackPanel();
            var options = new List<Button>();
            var border = new Border { Background=Ink("#1C232D"), CornerRadius=new CornerRadius(10), Padding=new Thickness(5),
                BorderBrush=Ink("#475364"), BorderThickness=new Thickness(1), Child=list, MinWidth=198 };
            menu.Child = border;
            for (int i=0; i<items.Length; i++) {
                int sel = i;
                var b = new Button { Content=items[i], Height=38, HorizontalContentAlignment=HorizontalAlignment.Left,
                    FontSize=13, Padding=new Thickness(12,5,12,5) };
                b.Style=(Style)window.FindResource(typeof(Button));
                StyleChoice(b,sel==active,false);
                b.Click += delegate { menu.IsOpen=false; select(sel); };
                list.Children.Add(b);
                options.Add(b);
            }
            border.PreviewKeyDown += (o,e) => {
                if (e.Key == Key.Escape) { menu.IsOpen=false; anchor.Focus(); e.Handled=true; }
                if (e.Key == Key.Up || e.Key == Key.Down) {
                    int i=options.FindIndex(b => b.IsKeyboardFocused);
                    options[(i + options.Count + (e.Key==Key.Up?-1:1))%options.Count].Focus();
                    e.Handled=true;
                }
            };
            KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Cycle);
            menu.IsOpen=true;
            options[Math.Max(0,active)].Focus();
        }
        private void PickSource(Button anchor, int i)
        {
            string[] labels = Layouts.Ports.Select(p => {
                string name = settings.NameOf(p);
                return name == p.Label() ? name : name + "  ·  " + p.Label();
            }).ToArray();
            Options(anchor,labels,Array.IndexOf(Layouts.Ports,Draft.Inputs[i]),
                k => { Draft.Assign(i,Layouts.Ports[k]); Modified(); });
        }
        private void DrawPreview()
        {
            Grid preview = Get<Grid>("Preview");
            preview.Children.Clear();
            Rect[] regions = Regions(Draft.Layout);
            string[] positions = Draft.Layout.Positions();
            const double width=647, height=268;
            for (int i=0; i<regions.Length; i++) {
                int n=i;
                Rect r = regions[i];
                double w=Math.Round(r.Width*width)-4, h=Math.Round(r.Height*height)-4;
                Port input = Draft.Inputs[i];
                int c=Array.IndexOf(Layouts.Ports,input);
                string[] deep={"#123334","#2D284F","#432F26","#243652"};
                string[] light={"#195B56","#493F7A","#6A4932","#315683"};
                string[] foreground={"#94F6DC","#D1C2FF","#FFD3A3","#B2D8FF"};
                var tone = Ink(foreground[c]);
                bool compact = h<102 || w<175;
                var b = new Button { HorizontalAlignment=HorizontalAlignment.Left, VerticalAlignment=VerticalAlignment.Top, Width=w, Height=h,
                    Margin=new Thickness(Math.Round(r.X*width)+2,Math.Round(r.Y*height)+2,0,0), Padding=new Thickness(0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch,
                    BorderBrush=Ink("#35FFFFFF"), BorderThickness=new Thickness(1), AllowDrop=true,
                    Background=new LinearGradientBrush(ColorOf(light[c]),ColorOf(deep[c]),35) };
                string name=settings.NameOf(input), place=positions[n];
                string description=place + " · " + (name == input.Label() ? "" : name+" · ") + input.Label();
                b.ToolTip=description + "\nClick to choose an input or drag to swap.";
                Accessible(b,description + ". Change input.");
                var cell=new Grid { Clip=new RectangleGeometry(new Rect(0,0,w-2,h-2),7,7), Background=Brushes.Transparent };
                // Contours are drawn in the pane's coordinate space and clipped by its frame.
                var art=new Canvas { IsHitTestVisible=false };
                for (int j=0; j<10; j++) {
                    double y=h-(h*.05+j*5);
                    var figure = new PathFigure { StartPoint=new Point(w*.22+j*6,h+9) };
                    figure.Segments.Add(new BezierSegment(new Point(w*.60,y+7), new Point(w*.90,y+h*.17),
                        new Point(w+3,h*.40-j*7),true));
                    art.Children.Add(new Path { Data=new PathGeometry(new [] {figure}), Stroke=tone,
                        Opacity=.085, StrokeThickness=.95 });
                }
                cell.Children.Add(art);
                var badge = Text(place.ToUpperInvariant(),11,tone,true);
                badge.VerticalAlignment=VerticalAlignment.Top;
                badge.Margin=new Thickness(16,12,0,0);
                if (!compact) cell.Children.Add(badge);
                var arrow = Text("",12,tone);
                arrow.FontFamily=new FontFamily("Segoe MDL2 Assets");
                arrow.HorizontalAlignment=HorizontalAlignment.Right;
                arrow.VerticalAlignment=VerticalAlignment.Top;
                arrow.Margin=new Thickness(0,14,15,0);
                cell.Children.Add(arrow);
                var title=Text(name,compact?16:(h>180 ? 25 : 20),White,true);
                title.TextTrimming=TextTrimming.CharacterEllipsis;
                title.TextAlignment=TextAlignment.Center;
                var center=new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(10,compact?4:9,10,0), Children={title} };
                if (name!=input.Label()) {
                    var port=Text(input.Label(),compact?12:14,tone,true);
                    port.HorizontalAlignment=HorizontalAlignment.Center;
                    port.Margin=new Thickness(0,4,0,0);
                    center.Children.Add(port);
                }
                if (Draft.Layout.IsInset() && i==0) center.Margin = new Thickness(0,14,w*.36,0);
                cell.Children.Add(center);
                b.Content=cell;
                b.Click += delegate { PickSource(b,n); };
                EnableSwap(b,n);
                preview.Children.Add(b);
            }
        }
        private const string DragName="AW39.Switch.Pane";
        private void EnableSwap(Button b,int slot)
        {
            Point start=new Point();
            bool armed=false;
            b.PreviewMouseLeftButtonDown += (o,e) => { start=e.GetPosition(b); armed=true; };
            b.PreviewMouseLeftButtonUp += delegate {armed=false;};
            b.PreviewMouseMove += (o,e) => {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                Vector delta=e.GetPosition(b)-start;
                if (Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                armed=false;
                b.ReleaseMouseCapture();
                DragDrop.DoDragDrop(b,new DataObject(DragName, slot.ToString(CultureInfo.InvariantCulture)),DragDropEffects.Move);
            };
            b.DragOver += (o,e) => { e.Effects=e.Data.GetDataPresent(DragName,false) ? DragDropEffects.Move : DragDropEffects.None; e.Handled=true; };
            b.Drop += (o,e) => {
                int other;
                if (e.Data.GetDataPresent(DragName,false) && Int32.TryParse(e.Data.GetData(DragName,false) as string,out other)
                    && other>=0 && other<Draft.Layout.Count() && other!=slot) {
                    Draft.Assign(slot,Draft.Inputs[other]);
                    Modified();
                }
                e.Handled=true;
            };
        }
    }
}
