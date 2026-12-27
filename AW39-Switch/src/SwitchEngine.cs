using System;
using System.Diagnostics;
using System.Linq;

namespace AwSwitch
{
    // Commands are serialized by the UI. Each change starts with a fresh hardware read.
    internal sealed class SwitchEngine
    {
        private readonly IPanel panel;
        private int writes;

        internal SwitchEngine(IPanel panel) { this.panel = panel; }

        internal PanelState Status()
        {
            var state = panel.Read();
            panel.Supported.Validate(state);
            return state;
        }

        // Do not assume a successful SetVCPFeature means the display accepted the command.
        private PanelState WaitFor(Func<PanelState, bool> condition, string expected, int delay)
        {
            string last = "";
            var elapsed=Stopwatch.StartNew();
            bool missing=false;
            for (int attempt = 0; attempt < 40 && elapsed.ElapsedMilliseconds < 26000; attempt++) {
                panel.Pause(attempt == 0 ? delay : (attempt < 4 ? 250 : 700));
                try {
                    var current = Status();
                    if (condition(current)) return current;
                    last = current.Raw();
                    missing=false;
                    if (attempt>=16) break;
                } catch (DisplayInterrupted) { throw; }
                  catch (InvalidOperationException ex) { last = ex.Message; missing=true; }
            }
            if (missing) throw new DisplayInterrupted("The AW39 did not reconnect in time. No further changes sent. Refresh when Windows returns. "+last);
            throw new InvalidOperationException("Could not verify " + expected + ". " + last);
        }

        private PanelState Set(Feature feature, int value, Func<PanelState, bool> condition, string expected)
        {
            panel.Supported.ValidateWrite(feature, value);
            writes++;
            panel.Write(feature, value);
            return WaitFor(condition, expected, feature == Feature.Layout ? 600 : 250);
        }

        private PanelState Main(PanelState current, Port port)
        {
            if (current.Main == port) return current;
            // In single-source mode, only permit a return to the port that sent
            // the request. This AW39 reported 0F12 when HDMI 2 was selected over DP.
            Layouts.Check(current.Mode != Layout.Single || current.FirstRaw >> 8 == (int)port,
                "The monitor did not identify this computer's connection.");
            return Set(Feature.Main, (int)port, s => s.Main == port && s.Mode == current.Mode, "the main input");
        }

        private PanelState Others(PanelState current, PanelState target)
        {
            Layouts.Check(target.Mode == current.Mode && target.Mode != Layout.Single, "The split changed before the inputs could be assigned.");
            int packed = target.Merge(current.Packed);
            if (packed == current.Packed) return current;
            return Set(Feature.Others, packed,
                s => s.Mode == target.Mode && ((s.Packed ^ packed) & target.Mask) == 0, "the other inputs");
        }

        private PanelState SelectMain(PanelState current,PanelState target,bool newPair)
        {
            if (current.Main==target.Main) return current;
            // The AW39 rejects an attempt to place the current main input in
            // both halves. First put the requested pair on screen, then use
            // the two-window PBP swap, keeping Windows visible throughout.
            if (current.Mode.Count()==2 && !current.Mode.IsInset() && panel.Supported.VideoSwap &&
                ((target.Mode!=Layout.Single && target.Input(1)==current.Main) || current.Input(1)==target.Main)) {
                if (current.Input(1)!=target.Main) {
                    var staged=new PanelState((int)current.Mode,current.FirstRaw,(current.Packed & ~31) | (int)target.Main);
                    current=Others(current,staged);
                    newPair=true;
                }
                if (current.Main==target.Main) return current;
                Layouts.Check(current.Input(1)==target.Main,"The second pane changed before Video Swap.");
                if (newPair && target.Main==Port.USBC && target.Mode!=Layout.Single) {
                    // After a fresh USB-C assignment, a correct DDC reply can
                    // arrive before the Mac has established its half-width link.
                    panel.Pause(8000);
                    var settled=Status();
                    if (!current.Matches(settled))
                        throw new DisplayInterrupted("The split changed while USB-C connected. Kept the newer picture.");
                    current=settled;
                }
                var previous=current.Main;
                var mode=current.Mode;
                return Set(Feature.Swap,0xF010,
                    s=>s.Mode==mode && s.Main==target.Main && s.Input(1)==previous,"Video Swap");
            }
            return Main(current,target.Main);
        }

        private PanelState Move(PanelState current, PanelState target, Port home)
        {
            if (current.Matches(target)) return current;
            if (target.Mode == Layout.Single) {
                // Return the PC to window 1 before turning the other windows off.
                current = SelectMain(current, target, false);
                if (current.Mode != Layout.Single)
                    current = Set(Feature.Layout, 0, target.Matches, "full screen");
                return current;
            }
            bool newPair=target.Mode!=current.Mode;
            if (newPair)
                current = Set(Feature.Layout, (int)target.Mode, s => s.Mode == target.Mode, target.Mode.Label());
            current = SelectMain(current, target, newPair);
            current = Others(current, target);
            if (!target.Matches(current)) return WaitFor(target.Matches, "the final layout", 250);
            return current;
        }

        private void ValidateTarget(PanelState target)
        {
            panel.Supported.Validate(target);
            for (int i = 1; i < target.Mode.Count(); i++)
                Layouts.Check(panel.Supported.Accepts(target.Input(i)), "The monitor does not support one of these inputs.");
        }

        private Change Execute(PanelState before, PanelState target, Port home)
        {
            ValidateTarget(target);
            Layouts.Check(panel.Supported.Accepts(home), "The return input is unavailable.");
            writes = 0;
            try {
                var result = Move(before, target, home);
                return new Change { Before = before, After = result };
            } catch (DisplayInterrupted) { throw; }
              catch (Exception failure) {
                if (writes == 0) throw;
                string recovery;
                try {
                    var now = WaitFor(s => true, "monitor availability", 400);
                    Move(now, before, home);
                    recovery = "The previous view is back.";
                } catch (DisplayInterrupted) { throw; }
                  catch (Exception) {
                    recovery = "Could not verify recovery. On the monitor, select " + home.Label() + " and turn PIP/PBP off.";
                }
                throw new InvalidOperationException(failure.Message + " " + recovery, failure);
            }
        }

        internal Change Apply(Profile profile, Port home, bool toggle)
        {
            var before = Status();
            var target = PanelState.For(profile, before.Packed);
            Layouts.Check(target.Includes(home), "Keep " + home.Label() + " in one pane so this PC can still control the monitor.");
            if (toggle && target.Matches(before)) target = PanelState.Full(home, before.Packed);
            return Execute(before, target, home);
        }

        internal Change Full(Port home)
        {
            var before = Status();
            return Execute(before, PanelState.Full(home, before.Packed), home);
        }

        internal Change Undo(Change trial, Port home)
        {
            var now = WaitFor(s => true, "monitor availability", 0);
            if (trial.Before.Matches(now)) return new Change { Before = now, After = now };
            Layouts.Check(now.Matches(trial.After), "The layout changed elsewhere. Leaving that change in place.");
            ValidateTarget(trial.Before);
            var result = Move(now, trial.Before, home);
            return new Change { Before = now, After = result };
        }
    }
}
