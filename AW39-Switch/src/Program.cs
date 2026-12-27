using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: AssemblyTitle("AW39 Switch")]
[assembly: AssemblyDescription("Alienware AW3926QW layouts and ShareFrame presentation controls")]
[assembly: AssemblyProduct("AW39 Switch")]
[assembly: AssemblyVersion("2.4.1.0")]
[assembly: AssemblyFileVersion("2.4.1.0")]

namespace AwSwitch
{
    internal static class Program
    {
        private const string Prefix=@"Local\AW39Switch.178c7a19.";
        private static readonly string[] Verbs = { "show","tray","slot1","slot2","slot3","slot4","full","stack","share","usb" };

        internal static string Parse(string[] args)
        {
            if (args.Length==0) return "show";
            if (args.Length==1 && args[0]=="--tray") return "tray";
            if (args.Length==1 && args[0]=="--full") return "full";
            if (args.Length==1 && args[0]=="--stack") return "stack";
            if (args.Length==1 && args[0]=="--share") return "share";
            if (args.Length==2 && args[0]=="--toggle" && new [] {"1","2","3","4"}.Contains(args[1])) return "slot"+args[1];
            if (args.Length==1 && args[0]=="--status") return "status";
            if (args.Length==1 && args[0]=="--usb-status") return "usb-status";
            if (args.Length==1 && args[0]=="--usb") return "usb";
            if (args.Length==1 && args[0]=="--link") return "link";
            if (args.Length==1 && args[0]=="--display-check") return "display-check";
            return null;
        }
        [STAThread]
        public static int Main(string[] args)
        {
            try {
                string command=Parse(args);
                if (command==null) {
                    MessageBox.Show("Open without arguments to edit presets.\n\n--tray    Start hidden\n--share    Open Teams sharing controls\n--stack    DisplayPort + USB-C + HDMI 2\n--toggle 1    Toggle a saved preset (1–4)\n--full    Return to full screen\n--usb    Switch the entire USB hub in an existing DP + USB-C split\n--usb-status    Check USB readiness without switching\n--status    Read the current layout\n--display-check    Inspect Windows display events\n--link    Print the Windows display report","AW39 Switch");
                    return 2;
                }
                // Standalone diagnostics must never forward a command to another
                // instance, create a DDC connection or register any global shortcuts.
                if (command=="link") return DisplayCheck.ConsoleReport();
                if (command=="display-check") {
                    var diagnostics=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                    return diagnostics.Run(new DisplayCheck().Window);
                }
                if (command=="status" || command=="usb-status") {
                    try {
                        if (command=="usb-status") Console.WriteLine(WindowsHub.Describe());
                        var display=new WindowsDdc();
                        var state=new SwitchEngine(display).Status();
                        Console.WriteLine("AW3926QW  "+state.Description().Replace("·","|")+"  "+state.Raw());
                        if (command=="usb-status") {
                            if (display.Supported.UsbSwitch) Console.WriteLine("USB association register E7={0:X4} (not the current owner)",display.ReadUsb());
                            Console.WriteLine(UsbHandoff.Blocked(state,display.Supported) ?? "Ready for a USB-only request. Eject drives attached to the monitor first.");
                        }
                        return 0;
                    } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
                }

                bool first;
                using (var mutex=new Mutex(true, Prefix+"Instance",out first)) {
                    if (!first) {
                        for (int i=0;i<20;i++) {
                            EventWaitHandle existing;
                            if (EventWaitHandle.TryOpenExisting(Prefix+command,out existing)) {
                                using(existing) existing.Set();
                                return 0;
                            }
                            Thread.Sleep(100);
                        }
                        throw new InvalidOperationException("The running copy did not accept this command. Let it finish starting, or quit and reopen AW39 Switch after an update.");
                    }
                    var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                    var files=new SettingsStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AW39 Switch"));
                    string warning=null;
                    Preferences settings;
                    try { settings=files.Load(); }
                    catch(Exception) {
                        warning="The saved presets could not be opened. Using the defaults. The old file is still in "+files.Path+".";
                        settings=Preferences.Defaults();
                        command="show";
                    }
                    var editor=new Editor(new WindowsDdc(),files,settings,true);
                    app.MainWindow=editor.Window;
                    var events=new List<EventWaitHandle>();
                    var registrations=new List<RegisteredWaitHandle>();
                    foreach (string verb in Verbs) {
                        string message=verb;
                        var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+message);
                        events.Add(signal);
                        registrations.Add(ThreadPool.RegisterWaitForSingleObject(signal,(o,timedOut) => {
                            if(!timedOut && !app.Dispatcher.HasShutdownStarted)
                                app.Dispatcher.BeginInvoke(new Action(()=>editor.Dispatch(message)));
                        },null,Timeout.Infinite,false));
                    }
                    try {
                        app.Startup += delegate { editor.StartDesktop(command,warning); };
                        return app.Run();
                    } finally {
                        foreach (var registration in registrations) registration.Unregister(null);
                        foreach (var handle in events) handle.Dispose();
                        mutex.ReleaseMutex();
                    }
                }
            } catch(Exception ex) {
                MessageBox.Show(ex.GetBaseException().Message,"AW39 Switch",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
