using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace InputLock
{
    [Flags]
    enum Scope { None = 0, Keyboard = 1, Mouse = 2, Both = 3 }

    class HotkeyWindow : NativeWindow
    {
        readonly Action<int> onHotkey;

        public HotkeyWindow(Action<int> onHotkey)
        {
            this.onHotkey = onHotkey;
            var cp = new CreateParams();
            cp.Parent = new IntPtr(-3); // HWND_MESSAGE: invisible message-only window
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) onHotkey((int)m.WParam);
            base.WndProc(ref m);
        }
    }

    class App : ApplicationContext
    {
#if TESTBUILD
        public const int DefaultSafetySeconds = 60;
        public static readonly bool IsTestBuild = true;
#else
        public const int DefaultSafetySeconds = 0;
        public static readonly bool IsTestBuild = false;
#endif
        const int HkBoth = 1, HkKeyboard = 2, HkMouse = 3, HkProbe = 99;

        readonly Options opt;
        public readonly Settings Settings;
        readonly HookEngine engine;
        readonly Overlay overlay;
        readonly Control ui;
        readonly NotifyIcon tray;
        readonly HotkeyWindow hotkeys;
        readonly System.Windows.Forms.Timer lockTimer;
        readonly Stopwatch lockClock = new Stopwatch();
        MainForm main;
        public readonly Icon AppIcon;
        readonly Icon iconOpen, iconLocked;

        public Scope Current { get; private set; }
        public bool Exiting { get; private set; }
        bool sessionSkipTest;
        bool stillRunningShown;
        bool hotkeysPaused;
        bool fullLockPending, hideAfterCheck, relockKeyboard; // state of an open check before a full lock
        int touchpadMode = Touchpad.ModeNone;
        int autoUnlock; // seconds after which the current lock ends by itself, 0 = never
        bool cleanedUp;

        public App(Options o, EventWaitHandle showSignal)
        {
            opt = o;
            Settings = Settings.Load(o.Config ?? Settings.DefaultPath());

            ui = new Control();
            IntPtr force = ui.Handle; // create the handle now so BeginInvoke works

            AppIcon = LoadIcon("app.ico", SystemInformation.IconSize) ?? SystemIcons.Shield;
            iconOpen = LoadIcon("tray_open.ico", SystemInformation.SmallIconSize) ?? AppIcon;
            iconLocked = LoadIcon("tray_locked.ico", SystemInformation.SmallIconSize) ?? AppIcon;

            overlay = new Overlay();

            engine = new HookEngine();
            engine.Verifier = Settings.VerifyPassword;
            engine.UnlockRequested += reason => Post(() => Unlock(reason));
            engine.WrongPassword += () => Post(() => Log("WRONG")); // the badge stays silent on purpose
            engine.Start();

            // If InputLock crashed earlier while the touchpad was off, turn it back on.
            if (Settings.TouchpadRestore != Touchpad.ModeNone)
            {
                Touchpad.Enable(Settings.TouchpadRestore);
                Settings.TouchpadRestore = Touchpad.ModeNone;
                Settings.Save();
            }

            lockTimer = new System.Windows.Forms.Timer { Interval = 250 };
            lockTimer.Tick += delegate { LockTick(); };

            tray = new NotifyIcon { Icon = iconOpen, Text = "InputLock - unlocked", Visible = !opt.Test };
            tray.ContextMenuStrip = BuildMenu();
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };

            if (!opt.Test || opt.SelfTest != null)
            {
                hotkeys = new HotkeyWindow(OnHotkey);
                RegisterHotkeys(true);
            }
            if (!opt.Test)
            {
                StartMenu.RepairIfMoved(Application.ExecutablePath);
                Autostart.RepairIfMoved(Application.ExecutablePath);
            }

            if (showSignal != null)
            {
                var t = new Thread(() => { while (showSignal.WaitOne()) Post(ShowMain); });
                t.IsBackground = true;
                t.Start();
            }

            SystemEvents.SessionEnding += OnSessionEnding;
            Application.ApplicationExit += delegate { Cleanup(); };

            if (opt.Lock != Scope.None)
                Post(() => DoLock(opt.Lock));
            else if (!opt.Tray)
                Post(ShowMain);

            if (!opt.Test && !Settings.HasPassword)
                Post(() => { ShowMain(); main.Go(new SetupPage(this, false)); });
        }

        void Post(Action a)
        {
            try { if (!ui.IsDisposed) ui.BeginInvoke(a); } catch { }
        }

        static Icon LoadIcon(string name, Size size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    return s == null ? null : new Icon(s, size);
            }
            catch { return null; }
        }

        void Log(string line)
        {
            if (opt.Log == null) return;
            try { File.AppendAllText(opt.Log, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine); }
            catch { }
        }

        // ---------- tray ----------

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            var open = new ToolStripMenuItem("Open InputLock", null, delegate { ShowMain(); });
            open.Font = new Font(open.Font, FontStyle.Bold);
            var kb = new ToolStripMenuItem("Lock keyboard", null, delegate { RequestLock(Scope.Keyboard); });
            var ms = new ToolStripMenuItem("Lock mouse && touchpad", null, delegate { RequestLock(Scope.Mouse); });
            var both = new ToolStripMenuItem("Lock keyboard + mouse", null, delegate { RequestLock(Scope.Both); });
            var unlock = new ToolStripMenuItem("Unlock", null, delegate { Unlock("tray"); });
            var settings = new ToolStripMenuItem("Settings\u2026", null, delegate { OpenSettings(); });
            var exit = new ToolStripMenuItem("Exit", null, delegate { ExitApp(); });
            m.Items.AddRange(new ToolStripItem[] { open, new ToolStripSeparator(), kb, ms, both, unlock, new ToolStripSeparator(), settings, exit });
            m.Opening += delegate
            {
                kb.Enabled = ms.Enabled = Current == Scope.None && !Busy;
                both.Enabled = (Current == Scope.None || Current == Scope.Keyboard) && !Busy;
                unlock.Enabled = Current != Scope.None;
                settings.Enabled = Current == Scope.None && !Busy;
                kb.ShortcutKeyDisplayString = Settings.LockKeyboard.IsEmpty ? "" : Settings.LockKeyboard.ToString();
                ms.ShortcutKeyDisplayString = Settings.LockMouse.IsEmpty ? "" : Settings.LockMouse.ToString();
                both.ShortcutKeyDisplayString = Settings.LockBoth.IsEmpty ? "" : Settings.LockBoth.ToString();
            };
            return m;
        }

        void Balloon(string title, string text)
        {
            if (opt.Test) return;
            tray.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
        }

        public void NotifyStillRunning()
        {
            if (stillRunningShown) return;
            stillRunningShown = true;
            Balloon("InputLock is still running", "Click the lock icon in the taskbar tray to open it, or use your lock shortcuts.");
        }

        /// <summary>The one window. Created when it is first needed.</summary>
        public MainForm Main
        {
            get
            {
                if (main == null || main.IsDisposed) main = new MainForm(this);
                return main;
            }
        }

        /// <summary>Setup or the check before a full lock is open, so new lock requests are ignored.</summary>
        bool Busy { get { return main != null && !main.IsDisposed && main.Busy; } }

        public void ShowMain()
        {
            if (opt.Test && opt.SelfTest == null) return;
            Main.RefreshState();
            if (!main.Visible) main.Show();
            if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal;
            main.Activate();
            main.BringToFront();
        }

        void RefreshMain()
        {
            if (main != null && !main.IsDisposed) main.RefreshState();
        }

        // ---------- hotkeys ----------

        void OnHotkey(int id)
        {
            if (id == HkBoth) RequestLock(Scope.Both);
            else if (id == HkKeyboard) RequestLock(Scope.Keyboard);
            else if (id == HkMouse) RequestLock(Scope.Mouse);
        }

        void UnregisterHotkeys()
        {
            if (hotkeys == null) return;
            Native.UnregisterHotKey(hotkeys.Handle, HkBoth);
            Native.UnregisterHotKey(hotkeys.Handle, HkKeyboard);
            Native.UnregisterHotKey(hotkeys.Handle, HkMouse);
        }

        void RegisterHotkeys(bool notify)
        {
            if (hotkeys == null) return;
            UnregisterHotkeys();
            string failed = "";
            failed += Reg(HkBoth, Settings.LockBoth);
            failed += Reg(HkKeyboard, Settings.LockKeyboard);
            failed += Reg(HkMouse, Settings.LockMouse);
            if (failed.Length > 0 && notify)
                Balloon("Some shortcuts are taken", "Already used by another app:" + failed + "\nPick others in InputLock settings.");
        }

        /// <summary>Switches the lock shortcuts off while a new combination is being recorded, and back on afterwards.</summary>
        public void PauseHotkeys(bool pause)
        {
            if (hotkeysPaused == pause) return;
            hotkeysPaused = pause;
            if (pause) UnregisterHotkeys();
            else RegisterHotkeys(false);
        }

        string Reg(int id, Hotkey h)
        {
            if (h.IsEmpty) return "";
            return Native.RegisterHotKey(hotkeys.Handle, id, h.Mods | Native.MOD_NOREPEAT, h.Vk) ? "" : "\n" + h;
        }

        /// <summary>True if the combination is free to use as a global shortcut.</summary>
        bool CanRegister(Hotkey h)
        {
            if (hotkeys == null) return true;
            if (!Native.RegisterHotKey(hotkeys.Handle, HkProbe, h.Mods | Native.MOD_NOREPEAT, h.Vk)) return false;
            Native.UnregisterHotKey(hotkeys.Handle, HkProbe);
            return true;
        }

        /// <summary>Returns what's wrong with a new lock shortcut, or null if it's fine.</summary>
        public string CheckLockShortcut(Hotkey h, Hotkey replaces)
        {
            if (h.IsEmpty) return null;
            if (!h.HasStrongModifier) return "Use Ctrl, Alt or Win plus another key, so it isn't pressed by accident.";
            if (h.SameAs(Settings.Unlock)) return "That can't be used, because it is your unlock combo.";
            foreach (var other in new[] { Settings.LockKeyboard, Settings.LockMouse, Settings.LockBoth })
                if (!other.SameAs(replaces) && other.SameAs(h)) return h + " is already used by another lock.";
            if (!CanRegister(h)) return h + " is already used by Windows or another app.";
            return null;
        }

        /// <summary>Returns what's wrong with a new unlock combo, or null if it's fine.</summary>
        public string CheckUnlockCombo(Hotkey h)
        {
            if (h.IsEmpty || !h.HasStrongModifier) return "The combo needs Ctrl, Alt or Win plus another key.";
            foreach (var other in new[] { Settings.LockKeyboard, Settings.LockMouse, Settings.LockBoth })
                if (other.SameAs(h)) return h + " is already one of your lock shortcuts.";
            return null;
        }

        // ---------- settings ----------

        void OpenSettings()
        {
            if (Current != Scope.None || Busy) return;
            ShowMain();
            main.Open(NavPage.Shortcuts, false);
        }

        public bool SaveSettings()
        {
            if (Settings.Save()) return true;
            MessageBox.Show(main, "Couldn't save settings to\n" + Settings.FilePath, "InputLock", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        // ---------- locking ----------

        public void RequestLock(Scope s)
        {
            if (Exiting || Busy) return;
            if (Current == s) return;
            if (Current != Scope.None && !(Current == Scope.Keyboard && s == Scope.Both)) return;

            if (s == Scope.Both && (!Settings.HasPassword || NeedsCheck)) StartFullLockCheck();
            else DoLock(s);
        }

        bool NeedsCheck { get { return Settings.TestBeforeBoth && !sessionSkipTest; } }

        /// <summary>Before a full lock: makes sure a password exists, and that the user proves they can unlock.</summary>
        void StartFullLockCheck()
        {
            hideAfterCheck = main == null || main.IsDisposed || !main.Visible;
            relockKeyboard = Current == Scope.Keyboard;
            if (relockKeyboard) Unlock("check"); // the check needs the keyboard
            fullLockPending = true;
            ShowMain();
            main.TopMost = true;
            if (Settings.HasPassword) main.Go(new LockCheckPage(this));
            else main.Go(new SetupPage(this, true));
        }

        /// <summary>A password now exists; go on with the check, or lock if the check is switched off.</summary>
        public void ContinueFullLock()
        {
            if (NeedsCheck) main.Go(new LockCheckPage(this));
            else ConfirmFullLock(false);
        }

        public void ConfirmFullLock(bool skipFromNowOn)
        {
            if (!fullLockPending) return;
            if (skipFromNowOn) sessionSkipTest = true;
            AbandonFullLock();
            main.GoHome();
            DoLock(Scope.Both);
        }

        /// <summary>Puts everything back as it was before the check: window hidden, keyboard locked.</summary>
        public void CancelFullLock()
        {
            if (!fullLockPending) return;
            bool hide = hideAfterCheck, relock = relockKeyboard;
            AbandonFullLock();
            main.GoHome();
            if (hide) main.Hide();
            if (relock && Current == Scope.None && !Exiting) DoLock(Scope.Keyboard);
        }

        public void AbandonFullLock()
        {
            fullLockPending = hideAfterCheck = relockKeyboard = false;
            main.TopMost = false;
        }

        void DoLock(Scope s)
        {
            bool kb = (s & Scope.Keyboard) != 0;
            bool ms = (s & Scope.Mouse) != 0;

            engine.SetCombo(Settings.Unlock);
            if (!engine.Apply(kb ? HookEngine.KbBlock : (ms ? HookEngine.KbWatch : HookEngine.KbOff), ms))
            {
                engine.Apply(HookEngine.KbOff, false);
                Log("ERROR hook");
                if (!opt.Test)
                    MessageBox.Show("Windows refused to let InputLock lock the input. Nothing was locked.", "InputLock", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (ms && Settings.DisableTouchpad && !opt.NoTouchpad && touchpadMode == Touchpad.ModeNone)
            {
                touchpadMode = Touchpad.Disable();
                if (touchpadMode != Touchpad.ModeNone)
                {
                    Settings.TouchpadRestore = touchpadMode;
                    Settings.Save();
                }
                Log("TOUCHPAD off mode=" + touchpadMode);
            }

            Current = s;
            if (ms && main != null && main.Visible) main.Hide();
            if (Settings.ShowBadge)
                overlay.ShowBadge(s == Scope.Both ? "Keyboard and mouse locked" : s == Scope.Keyboard ? "Keyboard locked" : "Mouse and touchpad locked");
            tray.Icon = iconLocked;
            tray.Text = s == Scope.Both ? "InputLock - keyboard & mouse locked" : s == Scope.Keyboard ? "InputLock - keyboard locked" : "InputLock - mouse locked";
            autoUnlock = Settings.AutoUnlockSeconds;
            lockClock.Restart();
            if (autoUnlock > 0 || opt.SafetySeconds > 0) { lockTimer.Start(); LockTick(); }
            if (main != null && !main.IsDisposed) main.GoHome(); // where the Unlock button is
            Log("LOCKED " + s);

            string auto = autoUnlock > 0 ? " It unlocks by itself after " + Duration(autoUnlock) + "." : "";
            if (s == Scope.Mouse) Balloon("Mouse & touchpad locked", "Press your secret unlock combo to unlock." + auto);
            if (s == Scope.Keyboard) Balloon("Keyboard locked", "Click the tray icon and press Unlock when you're done." + auto);
        }

        public static string Duration(int seconds)
        {
            if (seconds % 60 != 0) return seconds + " seconds";
            return seconds == 60 ? "1 minute" : seconds / 60 + " minutes";
        }

        /// <summary>Time until the lock ends by itself, or 0 if it doesn't.</summary>
        public int SecondsLeft
        {
            get { return Current == Scope.None || autoUnlock == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(autoUnlock - lockClock.Elapsed.TotalSeconds)); }
        }

        void LockTick()
        {
            if (Current == Scope.None) { lockTimer.Stop(); return; }
            double passed = lockClock.Elapsed.TotalSeconds;
            if (autoUnlock > 0 && passed >= autoUnlock)
            {
                string after = Duration(autoUnlock);
                Unlock("timer");
                Balloon("Unlocked", "The lock ended by itself after " + after + ".");
                return;
            }
            if (opt.SafetySeconds > 0)
            {
                if (passed >= opt.SafetySeconds) { Unlock("safety"); return; }
                overlay.SetCountdown("test build \u00B7 auto-unlock in " + (int)Math.Ceiling(opt.SafetySeconds - passed) + " s");
            }
            var page = main == null || main.IsDisposed ? null : main.Current as LockPage;
            if (page != null) page.Tick();
        }

        void RestoreTouchpad()
        {
            if (touchpadMode == Touchpad.ModeNone) return;
            bool ok = Touchpad.Enable(touchpadMode);
            Log("TOUCHPAD on ok=" + ok);
            touchpadMode = Touchpad.ModeNone;
            Settings.TouchpadRestore = Touchpad.ModeNone;
            Settings.Save();
        }

        public void Unlock(string reason)
        {
            if (Current == Scope.None) return;
            engine.Apply(HookEngine.KbOff, false);
            RestoreTouchpad();
            Current = Scope.None;
            lockTimer.Stop();
            overlay.HideBadge();
            tray.Icon = iconOpen;
            tray.Text = "InputLock - unlocked";
            RefreshMain();
            Log("UNLOCKED reason=" + reason);
            if (opt.ExitOnUnlock) ExitApp();
        }

        void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            Unlock("session-end");
        }

        public void ExitApp()
        {
            if (Exiting) return;
            Exiting = true;
            Unlock("exit");
            Cleanup();
            ExitThread();
        }

        void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            try { engine.Apply(HookEngine.KbOff, false); } catch { }
            try { engine.Stop(); } catch { }
            try { RestoreTouchpad(); } catch { }
            try { UnregisterHotkeys(); } catch { }
            try { SystemEvents.SessionEnding -= OnSessionEnding; } catch { }
            try { tray.Visible = false; tray.Dispose(); } catch { }
        }

        /// <summary>Last-resort handler: never leave input locked after an unexpected error.</summary>
        public void Emergency(Exception ex, bool fatal)
        {
            Log("CRASH " + (ex == null ? "?" : ex.ToString().Replace(Environment.NewLine, " | ")));
            try { engine.Apply(HookEngine.KbOff, false); } catch { }
            try { RestoreTouchpad(); } catch { }
            try { overlay.HideBadge(); } catch { }
            Current = Scope.None;
            try { tray.Icon = iconOpen; RefreshMain(); } catch { }
            if (fatal) { try { engine.Stop(); } catch { } }
        }

#if TESTBUILD
        public Overlay Badge { get { return overlay; } }
        public ContextMenuStrip TrayMenu { get { return tray.ContextMenuStrip; } }
        public IntPtr HotkeyHandle { get { return hotkeys.Handle; } }

        /// <summary>Renders every page to PNG files (used to check the layout without touching input).</summary>
        public void Screenshots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartMenu.IgnoreExisting = true;
            if (!Settings.HasPassword) Settings.SetPassword("test1234");
            var f = Main;
            Snap(f, Path.Combine(dir, "main.png"));
            f.Open(NavPage.Shortcuts, false); Snap(f, Path.Combine(dir, "shortcuts.png"));
            f.Open(NavPage.Security, false); Snap(f, Path.Combine(dir, "security.png"));
            f.Open(NavPage.Options, false); Snap(f, Path.Combine(dir, "options.png"));
            f.Go(new PasswordPage(this)); Snap(f, Path.Combine(dir, "change_password.png"));
            f.Go(new ComboPage(this)); Snap(f, Path.Combine(dir, "unlock_combo.png"));
            f.Go(new ResetPage(this)); Snap(f, Path.Combine(dir, "reset.png"));
            f.Go(new SetupPage(this, false)); Snap(f, Path.Combine(dir, "setup.png"));
            f.Go(new LockCheckPage(this)); Snap(f, Path.Combine(dir, "lock_test.png"));
            f.GoHome();
            Current = Scope.Keyboard;
            Snap(f, Path.Combine(dir, "main_keyboard_locked.png"));
            Current = Scope.None;
            f.Dispose();
            // The badge is shown over the top of a browser window, which is where it usually sits.
            foreach (var st in new[] { Tuple.Create("badge.png", 0.0), Tuple.Create("badge_shrinking.png", 0.5), Tuple.Create("badge_small.png", 1.0) })
                using (var canvas = new Bitmap(Ui.S(640), Ui.S(84)))
                using (var g = Graphics.FromImage(canvas))
                {
                    DrawBrowserTop(g, canvas.Width, canvas.Height);
                    Overlay.DrawAsShown(g, canvas, "Keyboard and mouse locked", st.Item2);
                    canvas.Save(Path.Combine(dir, st.Item1));
                }
        }

        /// <summary>A plain, made-up browser: a tab strip with one tab, and a toolbar with an address bar.</summary>
        static void DrawBrowserTop(Graphics g, int w, int h)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Color ink = Color.FromArgb(70, 75, 85);
            int strip = Ui.S(38);
            g.Clear(Color.FromArgb(190, 212, 243));
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, 0, strip, w, h - strip);
            using (var b = new SolidBrush(Color.White))
            using (var p = Theme.Round(new RectangleF(Ui.S(10), Ui.S(7), Ui.S(150), strip), Ui.S(8))) g.FillPath(b, p);
            using (var b = new SolidBrush(Color.FromArgb(226, 233, 243)))
            using (var p = Theme.Round(new RectangleF(Ui.S(112), strip + Ui.S(7), w - Ui.S(124), Ui.S(32)), Ui.S(16))) g.FillPath(b, p);
            string[] nav = { "\uE72B", "\uE72A", "\uE72C" };
            if (Theme.HasIcons)
                for (int i = 0; i < nav.Length; i++)
                    Theme.Glyph(g, nav[i], 10f, new Rectangle(Ui.S(10 + i * 32), strip + Ui.S(7), Ui.S(32), Ui.S(32)), ink);
            using (var font = new Font("Segoe UI", 9f))
            using (var b = new SolidBrush(ink))
            {
                g.DrawString("New tab", font, b, Ui.S(22), Ui.S(13));
                g.DrawString("example.com", font, b, Ui.S(126), strip + Ui.S(14));
            }
        }

        /// <summary>Captures a window as Windows really draws it, title bar and rounded corners included.</summary>
        static void Snap(Form f, string path)
        {
            f.StartPosition = FormStartPosition.Manual;
            var area = Screen.PrimaryScreen.WorkingArea; // off-screen, Windows may rescale the window
            f.Location = area.Location;
            if (f.Bounds.Contains(Cursor.Position)) f.Left = area.Right - f.Width; // keep hover effects out of the picture
            f.Show();
            var mf = f as MainForm;
            if (mf != null) mf.RefreshState();
            f.Activate();
            SendMessage(f.Handle, 0x0127 /* WM_CHANGEUISTATE */, (IntPtr)0x00010001 /* hide focus rectangles */, IntPtr.Zero);
            var wait = System.Diagnostics.Stopwatch.StartNew(); // let the opening animation finish
            while (wait.ElapsedMilliseconds < 500) { Application.DoEvents(); Thread.Sleep(15); }

            SendMessage(f.Handle, 0x0086 /* WM_NCACTIVATE */, (IntPtr)1, IntPtr.Zero); // title bar as in the front window
            Application.DoEvents();
            RECT win, frame; // the window rectangle has invisible resize borders; the frame is what you see
            if (!GetWindowRect(f.Handle, out win) || DwmGetWindowAttribute(f.Handle, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out frame, 16) != 0)
                throw new InvalidOperationException("Couldn't measure the window for " + path);
            frame.Left++; frame.Top++; frame.Right--; frame.Bottom--; // drop the 1 px edge, which is captured as black
            using (var full = new Bitmap(win.Right - win.Left, win.Bottom - win.Top))
            using (var shot = new Bitmap(frame.Right - frame.Left, frame.Bottom - frame.Top))
            {
                using (var g = Graphics.FromImage(full))
                {
                    IntPtr dc = g.GetHdc();
                    bool ok = PrintWindow(f.Handle, dc, 2 /* PW_RENDERFULLCONTENT */);
                    g.ReleaseHdc(dc);
                    if (!ok) throw new InvalidOperationException("Couldn't capture the window for " + path);
                }
                using (var g = Graphics.FromImage(shot))
                using (var brush = new TextureBrush(full))
                using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, shot.Width - 1, shot.Height - 1), Ui.S(8)))
                using (var edge = new Pen(Color.FromArgb(200, 200, 200)))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    brush.TranslateTransform(win.Left - frame.Left, win.Top - frame.Top);
                    g.FillPath(brush, p);
                    g.DrawPath(edge, p);
                }
                shot.Save(path);
            }
            f.Hide();
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, int flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
#endif
    }
}
