using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AwSwitch
{
    internal enum Feature : byte { Main = 0x60, Swap = 0xE5, Usb = 0xE7, Others = 0xE8, Layout = 0xE9 }

    internal sealed class Features
    {
        private readonly HashSet<int> layouts;
        private readonly HashSet<int> ports;
        public readonly bool UsbSwitch, VideoSwap;

        private static HashSet<int> Values(string caps, string feature)
        {
            Match group = Regex.Match(caps, @"\b" + feature + @"\s*\(([\dA-F\s]+)\)", RegexOptions.IgnoreCase);
            Layouts.Check(group.Success, "The monitor did not advertise its " + feature + " values.");
            return new HashSet<int>(Regex.Split(group.Groups[1].Value.Trim(), @"\s+").Select(x => Convert.ToInt32(x, 16)));
        }
        public Features(string caps)
        {
            Layouts.Check(caps != null && Regex.IsMatch(caps, @"\bmodel\(\s*AW3926QW\s*\)", RegexOptions.IgnoreCase),
                "DDC did not identify this monitor as an AW3926QW.");
            Layouts.Check(Regex.IsMatch(caps, @"\bE8\b", RegexOptions.IgnoreCase), "This monitor did not advertise window source control.");
            layouts = Values(caps, "E9");
            ports = Values(caps, "60");
            VideoSwap = Regex.IsMatch(caps, @"\bE5\b", RegexOptions.IgnoreCase);
            UsbSwitch = Regex.IsMatch(caps, @"\bE7\s*\((?:\s*[0-9A-F]+\s+)*\s*FF(?:\s+[0-9A-F]+)*\s*\)", RegexOptions.IgnoreCase);
            Layouts.Check(layouts.Contains(0), "This monitor did not advertise full-screen mode.");
        }
        public bool Accepts(Layout l) { return Enum.IsDefined(typeof(Layout), l) && layouts.Contains((int)l); }
        public bool Accepts(Port p) { return Layouts.Known(p) && ports.Contains((int)p); }
        public void Validate(PanelState s)
        {
            Layouts.Check(Accepts(s.Mode), "This monitor does not report the requested layout.");
            Layouts.Check(Accepts(s.Main), "The monitor did not report a recognized main input.");
        }
        public void ValidateWrite(Feature feature, int value)
        {
            switch (feature) {
                case Feature.Swap:
                    Layouts.Check(VideoSwap && value==0xF010,"Video Swap is unavailable or the pane pair is invalid.");
                    break;
                case Feature.Usb:
                    // E7 also stores the input-to-upstream mapping. Only the single
                    // switch action is allowed. Never write the map back.
                    Layouts.Check(UsbSwitch && value == UsbHandoff.Toggle, "USB Switch is unavailable or the USB command is invalid.");
                    break;
                case Feature.Main:
                    Layouts.Check(Accepts((Port)value), "That port is not supported.");
                    break;
                case Feature.Layout:
                    Layouts.Check(Accepts((Layout)value), "That layout is not supported.");
                    break;
                case Feature.Others:
                    Layouts.Check(value >= 0 && value <= 65535 && Accepts((Port)(value & 31)),
                        "Unexpected window input value.");
                    break;
                default: throw new InvalidOperationException("Unsupported monitor operation.");
            }
        }
    }

    internal sealed class PanelState
    {
        public readonly Layout Mode;
        public readonly Port Main;
        public readonly int Packed;
        public readonly int FirstRaw;

        public PanelState(int layout, int primary, int secondaries)
        {
            Mode = (Layout)layout;
            // Many Dell panels return 0x0F0F for DP. Input codes occupy the low byte.
            Main = (Port)(primary & 255);
            FirstRaw = primary;
            Packed = secondaries;
            Layouts.Check(layout >= 0 && layout <= 255 && primary >= 0 && primary <= 65535
                && secondaries >= 0 && secondaries <= 65535, "Incomplete reply from the monitor.");
        }
        public Port Input(int i)
        {
            if (i == 0) return Main;
            if (i == 1) return (Port)(Packed & 31);
            if (i == 2) return (Port)((Packed >> 5) & 31);
            throw new ArgumentOutOfRangeException("i");
        }
        public int Mask { get { return Mode.Count() == 3 ? 1023 : Mode.Count() == 2 ? 31 : 0; } }
        public int Merge(int old) { return (old & ~Mask) | (Packed & Mask); }
        public bool Matches(PanelState other)
        {
            return other != null && Mode == other.Mode && Main == other.Main && ((Packed ^ other.Packed) & Mask) == 0;
        }
        public bool Includes(Port p)
        {
            return Enumerable.Range(0, Mode.Count()).Any(i => Input(i) == p);
        }
        public string Description()
        {
            return Mode.Label() + "  ·  " + String.Join(" / ", Enumerable.Range(0, Mode.Count()).Select(i => Input(i).Label()));
        }
        public string Raw()
        {
            return String.Format("E9={0:X2}  60={1:X4}  E8={2:X4}", (int)Mode, FirstRaw, Packed);
        }
        public static PanelState For(Profile p, int old)
        {
            p.Validate();
            int packed = (old & ~31) | (int)p.Inputs[1];
            if (p.Layout.Count() == 3) packed = (packed & ~(31 << 5)) | ((int)p.Inputs[2] << 5);
            return new PanelState((int)p.Layout, (int)p.Inputs[0], packed);
        }
        public static PanelState Full(Port port, int old)
        {
            return new PanelState(0, (int)port, old);
        }
        public Profile AsProfile(string name)
        {
            Layouts.Check(Mode != Layout.Single, "There is no active split to copy.");
            var ports = Enumerable.Range(0, Mode.Count()).Select(Input).ToList();
            if (ports.Count == 2) ports.Add(Layouts.Ports.First(p => !ports.Contains(p)));
            var profile = new Profile(name, Mode, ports.ToArray());
            profile.Validate();
            return profile;
        }
    }

    internal interface IPanel
    {
        Features Supported { get; }
        PanelState Read();
        void Write(Feature feature, int value);
        void Pause(int milliseconds);
    }

    internal sealed class Change
    {
        public PanelState Before, After;
        public bool Changed { get { return !Before.Matches(After); } }
    }
}
