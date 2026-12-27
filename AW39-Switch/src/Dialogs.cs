using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private Action cancelDialog;
        private Change trial;
        private readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
        private readonly Stopwatch elapsed=new Stopwatch();
        private Port trialHome;
        private EventHandler tick;

        private StackPanel OpenDialog(string heading, string detail, Action cancel)
        {
            Get<Grid>("Header").IsEnabled=false;
            Get<Grid>("Workspace").IsEnabled=false;
            Get<Grid>("Shade").Visibility=Visibility.Visible;
            var list=Get<StackPanel>("Dialog");
            list.Children.Clear();
            list.Children.Add(Text(heading,22,White,true));
            var intro=Text(detail,14,Muted);
            intro.TextWrapping=TextWrapping.Wrap;
            intro.Margin=new Thickness(0,8,0,17);
            list.Children.Add(intro);
            KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Cycle);
            cancelDialog=cancel;
            return list;
        }
        private void Dismiss()
        {
            Get<Grid>("Header").IsEnabled=true;
            Get<Grid>("Workspace").IsEnabled=true;
            Get<Grid>("Shade").Visibility=Visibility.Collapsed;
            Get<StackPanel>("Dialog").Children.Clear();
            cancelDialog=null;
        }
        private Button Actions(StackPanel list,string cancel,string accept,Action confirm)
        {
            var a=new Button { Content=cancel, MinWidth=100, Height=39, Margin=new Thickness(0,0,9,0) };
            var b=new Button { Content=accept, MinWidth=111, Height=39, Style=(Style)window.FindResource("Primary") };
            a.Click += delegate { if (cancelDialog!=null) cancelDialog(); };
            b.Click += delegate { confirm(); };
            list.Children.Add(new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,22,0,0), Children={a,b} });
            return b;
        }
        private void RenameDialog()
        {
            if (busy || Modal) return;
            var list=OpenDialog("Rename preset","Choose a name for slot "+(index+1)+".",Dismiss);
            var input=new TextBox { Text=Draft.Name, MaxLength=28, Height=40 };
            Accessible(input,"Preset name");
            list.Children.Add(input);
            Button done=Actions(list,"Cancel","Done",delegate {
                if (String.IsNullOrWhiteSpace(input.Text)) return;
                Draft.Name=input.Text.Trim();
                Dismiss();
                Modified();
            });
            done.IsDefault=true;
            input.TextChanged += delegate { done.IsEnabled=!String.IsNullOrWhiteSpace(input.Text); };
            input.SelectAll();
            input.Focus();
        }
        private void InputsDialog()
        {
            if (busy || Modal) return;
            var list=OpenDialog("Name inputs","Give each device a label across all presets. Leave a field blank to display its port name.",Dismiss);
            var editors=new TextBox[Layouts.Ports.Length];
            for (int i=0; i<editors.Length; i++) {
                var row=new Grid { Margin=new Thickness(0,4,0,4) };
                row.Children.Add(Text(Layouts.Ports[i].Label(),14,White,true));
                var input=new TextBox { Margin=new Thickness(110,0,0,0), Text=settings.Names[i], MaxLength=18, Height=38 };
                Accessible(input,Layouts.Ports[i].Label()+" label");
                editors[i]=input;
                row.Children.Add(input);
                list.Children.Add(row);
            }
            var done=Actions(list,"Cancel","Save names",delegate {
                settings.Names=editors.Select(e=>e.Text.Trim()).ToArray();
                Dismiss();
                if (Persist()) Note("Updated input names for all four presets.");
                Redraw();
            });
            done.IsDefault=true;
            editors[0].Focus(); editors[0].SelectAll();
        }

        private void BeginTrial(Change change, int slot, Profile profile, Port home)
        {
            trial=change;
            trialHome=home;
            if (interactive) Reveal();
            var list=OpenDialog("Keep this layout?", "Check each pane on the AW39. The previous view will return automatically if you don’t confirm.", Undo);
            string[] places=profile.Layout.Positions();
            for (int i=0; i<places.Length; i++) {
                var row=new Grid { Margin=new Thickness(0,4,0,4) };
                row.Children.Add(Text(places[i],14,Muted));
                var port=profile.Inputs[i];
                var label=Text(settings.NameOf(port)==port.Label()?port.Label():settings.NameOf(port)+" · "+port.Label(),14,White,true);
                label.HorizontalAlignment=HorizontalAlignment.Right;
                row.Children.Add(label);
                list.Children.Add(row);
            }
            var remaining=Text("Reverting in 20 seconds",14,Accent,true);
            remaining.Margin=new Thickness(0,17,0,0);
            list.Children.Add(remaining);
            var done=Actions(list,"Undo now","Keep and save",delegate {
                if (trial==null) return;
                timer.Stop();
                trial=null;
                profile.Confirmed=true;
                if (drafts[slot].SameSplit(profile)) drafts[slot].Confirmed=true;
                Dismiss();
                Commit(slot,profile);
            });
            if (tick!=null) timer.Tick-=tick;
            tick=delegate {
                int left=20-(int)elapsed.Elapsed.TotalSeconds;
                if (left<=0) { Undo(); return; }
                remaining.Text="Reverting in "+left+(left==1?" second":" seconds");
            };
            timer.Tick+=tick;
            elapsed.Restart();
            timer.Start();
            done.Focus();
        }

        private async void Undo()
        {
            if (trial==null || busy) return;
            timer.Stop();
            var active=trial;
            trial=null;
            Dismiss();
            Start("Restoring previous layout…");
            Exception failure=null;
            try {
                var reverted=await Task.Run(()=>engine.Undo(active,trialHome));
                State(reverted.After);
                Note("Restored your previous layout. The preview is still editable.");
            } catch(Exception e) { failure=e; }
            if (failure!=null) await RecoverStatus(failure);
            End();
        }
    }
}
