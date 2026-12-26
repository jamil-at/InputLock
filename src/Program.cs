using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("InputLock")]
[assembly: AssemblyDescription("Lock your keyboard, mouse and touchpad")]
[assembly: AssemblyProduct("InputLock")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Jamil Ahmed. MIT License.")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace InputLock
{
    class Options
    {
        public bool Test, Tray, ExitOnUnlock, NoTouchpad;
        public string Config, Log, SetPassword, Screenshots, SelfTest;
        public Scope Lock = Scope.None;
        public int SafetySeconds = App.DefaultSafetySeconds;

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (a)
                {
                    case "--tray": o.Tray = true; break;
                    case "--test": o.Test = true; break;
                    case "--exit-on-unlock": o.ExitOnUnlock = true; break;
                    case "--no-touchpad": o.NoTouchpad = true; break;
                    case "--config": o.Config = next; i++; break;
                    case "--log": o.Log = next; i++; break;
                    case "--set-password": o.SetPassword = next; i++; break;
                    case "--screenshots": o.Screenshots = next; i++; break;
                    case "--selftest": o.SelfTest = next; i++; break;
                    case "--safety":
                        int n;
                        if (next != null && int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) o.SafetySeconds = n;
                        i++;
                        break;
                    case "--lock":
                        string v = (next ?? "").ToLowerInvariant();
                        o.Lock = v == "keyboard" ? Scope.Keyboard : v == "mouse" ? Scope.Mouse : v == "both" ? Scope.Both : Scope.None;
                        i++;
                        break;
                }
            }
            // Automation switches are only honoured together with --test.
            if (!o.Test) { o.Lock = Scope.None; o.ExitOnUnlock = false; o.SetPassword = null; o.Screenshots = null; o.SelfTest = null; o.Log = null; o.Config = null; }
            if (!App.IsTestBuild) o.SafetySeconds = 0;
            return o;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            var opt = Options.Parse(args);
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (opt.SetPassword != null)
            {
                var s = Settings.Load(opt.Config ?? Settings.DefaultPath());
                s.SetPassword(opt.SetPassword);
                return s.Save() ? 0 : 1;
            }

            Mutex mutex = null;
            EventWaitHandle show = null;
            if (!opt.Test)
            {
                bool created;
                mutex = new Mutex(true, @"Local\InputLock.SingleInstance.v1", out created);
                if (!created)
                {
                    // Already running: ask that copy to show its window.
                    try { EventWaitHandle.OpenExisting(@"Local\InputLock.Show.v1").Set(); } catch { }
                    return 0;
                }
                show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\InputLock.Show.v1");
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            App app = null;
            Application.ThreadException += (s, e) =>
            {
                if (app != null) app.Emergency(e.Exception, false);
                MessageBox.Show("InputLock hit an unexpected error and unlocked everything to be safe.\n\n" + e.Exception.Message,
                    "InputLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                if (app != null) app.Emergency(e.ExceptionObject as Exception, true);
            };

            app = new App(opt, show);
#if TESTBUILD
            if (opt.Screenshots != null)
            {
                app.Screenshots(opt.Screenshots);
                app.ExitApp();
                return 0;
            }
            if (opt.SelfTest != null)
            {
                int failed = new SelfTest(app).Run(opt.SelfTest);
                app.ExitApp();
                return failed;
            }
#endif
            Application.Run(app);
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
