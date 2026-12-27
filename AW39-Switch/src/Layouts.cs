using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AwSwitch
{
    // Values are sent as hexadecimal DDC/CI feature values, never parsed from arbitrary commands.
    public enum Port { DisplayPort = 0x0F, HDMI1 = 0x11, HDMI2 = 0x12, USBC = 0x1B }
    public enum Layout
    {
        Single = 0x00, SmallInset = 0x21, LargeInset = 0x22,
        Halves = 0x24, WideRight = 0x29, WideLeft = 0x2A,
        StackRight = 0x31, StackLeft = 0x32, Columns = 0x34
    }

    public static class Layouts
    {
        public static readonly Port[] Ports = {
            Port.DisplayPort, Port.USBC, Port.HDMI1, Port.HDMI2
        };
        public static readonly Layout[] Choices = {
            Layout.StackRight, Layout.Columns, Layout.StackLeft, Layout.Halves,
            Layout.WideLeft, Layout.WideRight, Layout.SmallInset, Layout.LargeInset
        };
        public static string Label(this Port p)
        {
            switch (p) {
                case Port.DisplayPort: return "DisplayPort";
                case Port.USBC: return "USB-C";
                case Port.HDMI1: return "HDMI 1";
                case Port.HDMI2: return "HDMI 2";
                default: return "Unknown input";
            }
        }
        public static string Label(this Layout l)
        {
            switch (l) {
                case Layout.Single: return "Full screen";
                case Layout.StackRight: return "Stack right";
                case Layout.StackLeft: return "Stack left";
                case Layout.Columns: return "Three columns";
                case Layout.Halves: return "Equal halves";
                case Layout.WideLeft: return "Wide left";
                case Layout.WideRight: return "Wide right";
                case Layout.SmallInset: return "Small inset";
                case Layout.LargeInset: return "Large inset";
                default: return "Unknown layout";
            }
        }
        public static int Count(this Layout l)
        {
            if (l == Layout.Single) return 1;
            return l == Layout.StackLeft || l == Layout.StackRight || l == Layout.Columns ? 3 : 2;
        }
        public static bool IsInset(this Layout l)
        {
            return l == Layout.SmallInset || l == Layout.LargeInset;
        }
        // The indices throughout the app are monitor window numbers minus one.
        // Numbering goes clockwise from window 1 on stacked arrangements.
        public static string[] Positions(this Layout l)
        {
            switch (l) {
                case Layout.StackRight: return new [] { "Left", "Top right", "Bottom right" };
                case Layout.StackLeft: return new [] { "Right", "Bottom left", "Top left" };
                case Layout.Columns: return new [] { "Left", "Center", "Right" };
                case Layout.Single: return new [] { "Full screen" };
                default: return l.IsInset() ? new [] { "Main", "Inset" } : new [] { "Left", "Right" };
            }
        }
        public static void Check(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
        }
        public static bool Known(Port port) { return Ports.Contains(port); }
    }

    public class Profile
    {
        public string Name { get; set; }
        public Layout Layout { get; set; }
        public Port[] Inputs { get; set; }
        public bool Confirmed { get; set; }

        public Profile() { }
        public Profile(string name, Layout layout, params Port[] inputs)
        {
            Name = name;
            Layout = layout;
            Inputs = inputs;
        }
        public Profile Copy()
        {
            return new Profile(Name, Layout, (Port[])Inputs.Clone()) { Confirmed = Confirmed };
        }
        public void Validate()
        {
            Layouts.Check(!String.IsNullOrWhiteSpace(Name) && Name.Length <= 28 && !Name.Any(Char.IsControl),
                "Use a preset name of 1 to 28 characters.");
            Layouts.Check(Layouts.Choices.Contains(Layout), "Choose a supported split.");
            Layouts.Check(Inputs != null && Inputs.Length == 3 && Inputs.All(Layouts.Known)
                && Inputs.Distinct().Count() == 3, "Choose different ports for each pane.");
        }
        // Selecting an occupied port exchanges it with the pane being edited.
        public void Assign(int index, Port input)
        {
            Layouts.Check(index >= 0 && index < Layout.Count() && Layouts.Known(input), "Invalid pane or port.");
            int other = Array.IndexOf(Inputs, input);
            if (other == index) return;
            if (other >= 0) Inputs[other] = Inputs[index];
            Inputs[index] = input;
            Confirmed = false;
        }
        public bool SameSplit(Profile other)
        {
            return other != null && Layout == other.Layout &&
                Inputs.Take(Layout.Count()).SequenceEqual(other.Inputs.Take(Layout.Count()));
        }
    }

    public class Preferences
    {
        public static Profile ThreeSources()
        {
            return new Profile("USB-C + HDMI 2", Layout.StackRight, Port.DisplayPort, Port.USBC, Port.HDMI2) { Confirmed=true };
        }
        public Profile[] Presets { get; set; }
        public string[] Names { get; set; }
        public Port Home { get; set; }
        public bool Shortcuts { get; set; }
        public bool FollowMouse { get; set; }
        public int[] SmallMacInset { get; set; }
        public int[] LargeMacInset { get; set; }
        public int Selected { get; set; }

        public static Preferences Defaults()
        {
            return new Preferences {
                Presets = new [] {
                    ThreeSources(),
                    new Profile("USB-C + HDMI 1", Layout.StackRight, Port.DisplayPort, Port.USBC, Port.HDMI1) { Confirmed=true },
                    new Profile("Three columns", Layout.Columns, Port.DisplayPort, Port.USBC, Port.HDMI2),
                    new Profile("Picture in picture", Layout.SmallInset, Port.DisplayPort, Port.USBC, Port.HDMI1)
                },
                Names = new [] { "Windows PC", "Work Mac", "", "Private Mac" },
                Home = Port.DisplayPort, Shortcuts = true, Selected = 0
            };
        }

        public string NameOf(Port port)
        {
            int index = Array.IndexOf(Layouts.Ports, port);
            return (index < 0 || String.IsNullOrWhiteSpace(Names[index])) ? port.Label() : Names[index];
        }

        public void Validate()
        {
            Layouts.Check(Presets != null && Presets.Length == 4 && Presets.All(p => p != null)
                && Names != null && Names.Length == 4
                && Names.All(n => n != null && n.Length <= 18 && !n.Any(Char.IsControl))
                && Selected >= 0 && Selected < 4 && Layouts.Known(Home), "Invalid saved settings.");
            foreach (var p in Presets) p.Validate();
        }
    }

    internal sealed class SettingsStore
    {
        internal readonly string Path;
        public SettingsStore(string root)
        {
            Path = System.IO.Path.Combine(root, "layouts.json");
        }
        public Preferences Load()
        {
            if (!File.Exists(Path)) return Preferences.Defaults();
            Layouts.Check(new FileInfo(Path).Length <= 32768, "Saved settings are too large.");
            var data = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(Path));
            Layouts.Check(data != null, "Empty layout file.");
            data.Validate();
            return data;
        }
        public void Save(Preferences settings)
        {
            settings.Validate();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            string temp = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(settings), new UTF8Encoding(false));
                if (File.Exists(Path)) File.Replace(temp, Path, null);
                else File.Move(temp, Path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
