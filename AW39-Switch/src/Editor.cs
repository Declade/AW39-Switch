using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace AwSwitch
{
    internal sealed partial class Editor
    {
        private readonly Window window;
        private readonly SettingsStore store;
        private readonly Preferences settings;
        private readonly SwitchEngine engine;
        private DisplayCheck displayCheck;
        private readonly IPanel panel;
        private readonly Profile[] drafts;
        private readonly bool interactive;
        private bool busy, connected, quitting, pendingFull;
        private bool usbBusy;
        private Func<bool?> probeHub=WindowsHub.IsHere;
        private Func<string> storageWarning=()=>null;
        private Func<string> describeHub=WindowsHub.Describe;
        private Func<bool> heldKeys=UsbPressed;
        private int pendingStartupSlot = -1;
        private const int Original=4;
        private int index;
        private PanelState last;
        private Profile Draft { get { return drafts[index]; } }
        private bool Dirty { get { return !Draft.SameSplit(settings.Presets[index]) || Draft.Name != settings.Presets[index].Name; } }
        private bool Modal { get { return Get<Grid>("Shade").Visibility==Visibility.Visible; } }
        internal Window Window { get { return window; } }
        internal T Get<T>(string name) where T : FrameworkElement
        {
            return (T)window.FindName(name);
        }
        private void Click(string name, Action action)
        {
            Get<Button>(name).Click += delegate { action(); };
        }

        public Editor(IPanel target, SettingsStore files, Preferences prefs, bool desktop)
        {
            settings = prefs;
            store = files;
            panel = target;
            engine = new SwitchEngine(panel);
            interactive = desktop;
            drafts = settings.Presets.Select(p=>p.Copy()).ToArray();
            index = settings.Selected;
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                window=(Window)XamlReader.Load(stream);
            if (desktop) {
                var area=SystemParameters.WorkArea;
                double ratio=Math.Min(1,Math.Min((area.Width-24)/956,(area.Height-26)/718));
                window.Width=956*ratio;
                window.Height=718*ratio;
            }
            Get<CheckBox>("Keys").IsChecked=settings.Shortcuts;
            SetupSharing();
            SetupFollow();
            Get<CheckBox>("Keys").Click += delegate {
                settings.Shortcuts=Get<CheckBox>("Keys").IsChecked==true;
                RegisterKeys();
                if (Persist()) Note(settings.Shortcuts ? ShortcutSummary() : "Global shortcuts are off. You can still use the tray menu.");
                Redraw();
            };
            Click("Refresh", () => Refresh(false));
            Click("Capture", () => Refresh(true));
            Click("Save", SaveDraft);
            Click("Apply", delegate { Switch(index, false); });
            Click("FullScreen", Full);
            Click("Stack",delegate { Switch(Original,true); });
            Click("UsbSwitch",SwitchUsb);
            Click("UsbCheck",CheckUsb);
            Click("Aliases", InputsDialog);
            Click("Rename", RenameDialog);
            Click("ToTray", Hide);
            Click("DisplayCheck",ShowDisplayCheck);
            window.PreviewKeyDown += (o,e) => {
                if (e.Key == Key.Escape && cancelDialog != null) { cancelDialog(); e.Handled=true; }
                if (e.Key == Key.S && Keyboard.Modifiers==ModifierKeys.Control && !Modal && !busy) {
                    SaveDraft(); e.Handled=true;
                }
            };
            window.Closing += (o,e) => {
                if (busy) { e.Cancel=true; quitting=true; return; }
                if (trial!=null) { e.Cancel=true; quitting=true; Undo(); return; }
                StopFollowing();
                ShutdownSharing();
                if (displayCheck!=null) displayCheck.Window.Close();
                if (interactive) ReleaseDesktop();
            };
            Redraw();
        }

        private void ShowDisplayCheck()
        {
            if (displayCheck==null) {
                displayCheck=new DisplayCheck();
                displayCheck.Window.Closed+=delegate { displayCheck=null; };
            }
            if (displayCheck.Window.WindowState==WindowState.Minimized) displayCheck.Window.WindowState=WindowState.Normal;
            displayCheck.Window.Show();
            displayCheck.Window.Activate();
        }

        private void Note(string message, bool warning=false)
        {
            TextBlock info=Get<TextBlock>("Feedback");
            info.Text=message;
            info.ToolTip=message;
            info.Foreground=warning ? Warn : Muted;
            info.FontSize=message.Length>225?12:13;
            if (warning && !window.IsVisible && interactive && tray != null)
                tray.ShowBalloonTip(5000, "AW39 Switch", message, System.Windows.Forms.ToolTipIcon.Warning);
        }

        private void Guide()
        {
            if (last == null) { Note("Wake the AW39 and refresh to check the connection."); return; }
            if (!Draft.Inputs.Take(Draft.Layout.Count()).Contains(settings.Home)) {
                Note("Place " + settings.Home.Label()+" in one of the panes to keep Windows visible.",true); return;
            }
            if (Active(Draft)) {
                if (last.Mode==Layout.Halves && last.Main==Port.USBC && last.Input(1)==Port.DisplayPort)
                    Note(settings.FollowMouse
                        ? "Cross the middle of the divider to switch. Use the top or bottom to reach the ASUS. Keep USB drives off the monitor."
                        : "Mac on the left, Windows on the right. To move the mouse and keyboard across, enable Follow mouse on the Mac first, then here. Eject USB drives first.");
                else Note("The AW39 reports this layout. Full screen returns to "+settings.Home.Label()+".");
            } else if (Draft.Layout.IsInset()) {
                Note("The inset corner follows the monitor. To move it, use Change PIP Position in Alienware Command Center. PIP turns off Smart HDR.");
            } else if (Draft.Inputs[0] != settings.Home) {
                Note("Windows will move to a smaller pane. Changing the main source can also move USB control. Press Ctrl + Alt + 0 to return if shortcuts are enabled.",true);
            } else if (Draft.Confirmed) {
                Note("Press the preset shortcut once to apply this split and again for full screen. Switching takes a few seconds and disables Smart HDR.");
            } else {
                Note("Try this layout for 20 seconds. Choose Keep to save it, or it will switch back. The screen may go dark briefly and Smart HDR turns off.");
            }
        }

        private bool Active(Profile p)
        {
            return last != null && PanelState.For(p,last.Packed).Matches(last);
        }

        private void Redraw()
        {
            Get<TextBlock>("PresetTitle").Text=Draft.Name;
            Get<TextBlock>("Unsaved").Visibility=Dirty?Visibility.Visible:Visibility.Collapsed;
            DrawPresets();
            DrawChoices();
            DrawPreview();
            UpdateButtons();
            UpdateTray();
        }
        private void UpdateButtons()
        {
            bool online=connected && last!=null;
            bool available=online && panel.Supported.Accepts(Draft.Layout)
                && Draft.Inputs.Take(Draft.Layout.Count()).All(p=>panel.Supported.Accepts(p))
                && Draft.Inputs.Take(Draft.Layout.Count()).Contains(settings.Home);
            Get<Button>("Apply").IsEnabled=!busy && available;
            Get<Button>("Capture").IsEnabled=!busy && online && last.Mode!=Layout.Single;
            Get<Button>("FullScreen").IsEnabled=!busy && online;
            Get<Button>("Stack").IsEnabled=!busy && online && panel.Supported.Accepts(Layout.StackRight)
                && Preferences.ThreeSources().Inputs.Contains(settings.Home);
            Get<TextBlock>("StackHint").Text=ShortcutText(9);
            Get<TextBlock>("StackHint").Foreground=ShortcutColor(9);
            Get<Button>("UsbSwitch").IsEnabled=!busy;
            UpdateFollow();
            Get<Button>("Refresh").IsEnabled=!busy;
            Get<Button>("Save").IsEnabled=!busy && Dirty;
            Get<Button>("Apply").Content=busy ? "Working…" : Active(Draft) ? "Full screen" : Draft.Confirmed ? "Apply layout" : "Try layout";
            Get<TextBlock>("ReadyHint").Text = Dirty ? "Save to update the shortcut" :
                (ShortcutReady(index+1) ? "Toggle    " + ShortcutText(index+1) : ShortcutText(index+1));
            Get<Grid>("Workspace").IsHitTestVisible=!busy;
            if (shareInitialized) ShareState();
        }

        private void State(PanelState state)
        {
            last=state;
            connected=state!=null;
            ResetRoute();
            Get<System.Windows.Shapes.Ellipse>("Light").Fill=connected?Accent:Warn;
            Get<TextBlock>("Connection").Text=connected?state.Description():"Not connected";
            Get<TextBlock>("Connection").ToolTip=connected ? state.Raw() : "Check the video cable and DDC/CI switch.";
            if (state!=null) {
                Port arrived=(Port)(state.FirstRaw >> 8);
                if (Layouts.Known(arrived)) settings.Home=arrived;
                else if (state.Mode == Layout.Single) settings.Home=state.Main;
            }
            UpdateButtons();
        }

        private void Select(int slot)
        {
            if (busy || Modal) return;
            index = slot;
            Redraw();
            Guide();
        }
        private void Modified()
        {
            Draft.Confirmed = settings.Presets[index].Confirmed && Draft.SameSplit(settings.Presets[index]);
            Redraw();
            Guide();
        }
        private bool Persist()
        {
            try { store.Save(settings); return true; }
            catch(Exception e) { Note("Could not save your settings. "+e.Message,true); return false; }
        }
        private void Commit(int slot, Profile profile)
        {
            settings.Presets[slot]=profile.Copy();
            settings.Selected=slot;
            if (Persist()) Note("Saved “"+profile.Name+"” to preset "+(slot+1)+".");
            Redraw();
        }
        private void SaveDraft()
        {
            if (busy || Modal) return;
            try {
                Draft.Validate();
                Layouts.Check(Draft.Inputs.Take(Draft.Layout.Count()).Contains(settings.Home),
                    "Include " + settings.Home.Label() + " so Windows stays on screen.");
                Commit(index,Draft);
            } catch(Exception e) { Note(e.Message,true); }
        }
        private void Start(string working)
        {
            busy=true;
            Get<TextBlock>("Connection").Text=working;
            Get<System.Windows.Shapes.Ellipse>("Light").Fill=Warn;
            UpdateButtons();
            Note(usbBusy ? "Moving only the AW39 USB hub. Leave USB drives disconnected." :
                working.StartsWith("Reading") ? "Checking the current picture and input assignments." :
                "The monitor may briefly disconnect while Windows adjusts the resolution. Wait for the new layout before switching again.");
        }
        private void End()
        {
            busy=false;
            Redraw();
            if (quitting) window.Dispatcher.BeginInvoke(new Action(window.Close));
            else if (pendingFull) {
                pendingFull=false;
                pendingStartupSlot=-1;
                window.Dispatcher.BeginInvoke(new Action(Full));
            } else if (pendingStartupSlot>=0) {
                int slot=pendingStartupSlot;
                pendingStartupSlot=-1;
                window.Dispatcher.BeginInvoke(new Action(()=>Switch(slot,true)));
            }
        }
        private async void Refresh(bool copy,bool keepCapabilities=false)
        {
            if (busy || Modal) return;
            Start("Reading monitor…");
            try {
                var state=await Task.Run(()=> {
                    var d=panel as WindowsDdc;
                    if (d!=null && !copy && !keepCapabilities) d.Invalidate();
                    return engine.Status();
                });
                State(state);
                if (copy) {
                    var candidate=state.AsProfile(Draft.Name);
                    candidate.Confirmed=true;
                    drafts[index]=candidate;
                    Note("Copied the active inputs. Save the preset to recall them later.");
                } else Guide();
            } catch(Exception e) { if (!copy) State(null); Note(e.Message,true); }
            finally { End(); }
        }

        private void CheckUsb()
        {
            if (busy || Modal || trial!=null || quitting || drawing) return;
            string status=describeHub();
            Note(status);
            if (!window.IsVisible && interactive && tray!=null)
                tray.ShowBalloonTip(5000, "AW39 USB", status, System.Windows.Forms.ToolTipIcon.Info);
        }

        internal void SwitchUsb() { RunUsb(null,null); }
        private async void RunUsb(PanelState expected, Func<bool> stillAtEdge)
        {
            if (busy || Modal || trial!=null || quitting || drawing || picking) return;
            usbBusy=true;
            Start("Checking USB…");
            try {
                for (int i=0;expected==null && i<100 && heldKeys() && !quitting;i++) await Task.Delay(30);
                if (quitting || heldKeys()) {
                    State(last);
                    Note("USB stayed where it was. Release the mouse buttons and modifier keys first.",expected==null);
                    return;
                }
                Action sent=null;
                if (expected!=null) sent=delegate {
                    if (!window.Dispatcher.HasShutdownStarted) window.Dispatcher.BeginInvoke(new Action(delegate {
                        if (usbBusy) ShowFollowNotice(false);
                    }));
                };
                var result=await Task.Run(()=>UsbHandoff.Run(panel,probeHub,expected,stillAtEdge,sent,storageWarning));
                State(result.State);
                ObserveTransfer(result,expected!=null);
                if (notice!=null && !result.Verified) notice.Dismiss();
                if (expected!=null && !result.Verified && !result.Cancelled) PauseFollowing();
                if (expected!=null && result.BlockedByStorage)
                    ShowFollowNotice(false,result.Message==WindowsHub.Drive ? "Drive on AW39" : "Check USB");
                Note(result.Message,result.BlockedByStorage || (!result.Verified && !result.Cancelled));
            } catch(Exception e) { if (expected!=null) PauseFollowing(); State(null); Note(e.Message,true); }
            finally { usbBusy=false; End(); }
        }

        // Slot shortcuts always act on saved values. Clicking the main button tests the draft.
        internal async void Switch(int slot, bool saved)
        {
            if (usbBusy || drawing) return;
            if (busy && saved && last==null && !pendingFull) { pendingStartupSlot=slot; return; }
            if (busy || Modal || slot<0 || slot>Original || (slot==Original && !saved)) return;
            Profile selected=slot==Original ? Preferences.ThreeSources() : (saved ? settings.Presets[slot] : drafts[slot]).Copy();
            Port home=settings.Home;
            PauseForSwitch();
            Start("Switching layout…");
            Exception failure=null;
            try {
                var change=await Task.Run(()=>engine.Apply(selected,home,true));
                State(change.After);
                if (change.After.Mode == Layout.Single) {
                    Note("Full screen on "+change.After.Main.Label()+".");
                } else if (!selected.Confirmed && change.Changed) {
                    BeginTrial(change,slot,selected,home);
                } else {
                    Note("Applied “"+selected.Name+"”. The monitor confirmed the layout and input assignments.");
                }
            } catch(Exception e) { failure=e; }
            if (failure!=null) await RecoverStatus(failure);
            End();
        }

        private async Task RecoverStatus(Exception issue)
        {
            if (issue is DisplayInterrupted) {
                pendingFull=false;
                pendingStartupSlot=-1;
                State(null);
                Note(issue.Message,true);
                return;
            }
            try { State(await Task.Run(()=>engine.Status())); } catch { State(null); }
            Note(issue.Message,true);
        }

        internal async void Full()
        {
            if (usbBusy || drawing) return;
            if (busy) {
                pendingFull=true;
                Note("Full screen will return as soon as the monitor reconnects.");
                return;
            }
            if (trial != null) { timer.Stop(); trial=null; }
            if (Modal) Dismiss();
            Port home=settings.Home;
            PauseForSwitch();
            Start("Returning to "+home.Label()+"…");
            Exception failure=null;
            try {
                var change=await Task.Run(()=> engine.Full(home));
                State(change.After);
                Note("Full screen on "+home.Label()+". Your presets are still available.");
            } catch(Exception e) { failure=e; }
            if (failure!=null) await RecoverStatus(failure);
            End();
        }
    }
}
