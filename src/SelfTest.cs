#if TESTBUILD
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace InputLock
{
    /// <summary>
    /// Walks through the window the way a user would, by pressing its real buttons, and checks what happens.
    /// Test builds only. Locks started here are real but last a moment, and are ended by the test itself.
    /// </summary>
    class SelfTest
    {
        readonly App app;
        readonly List<string> lines = new List<string>();
        int failed;

        public SelfTest(App a) { app = a; }

        public int Run(string resultFile)
        {
            try { Steps(); }
            catch (Exception ex) { Check("no exception: " + ex, false); }
            if (Autostart.EntryName != "InputLock") Autostart.Remove(); // only the test entry, if a step failed halfway
            if (StartMenu.ShortcutName != "InputLock") StartMenu.Remove();
            app.Unlock("selftest-end");
            File.WriteAllLines(resultFile, lines.ToArray());
            return failed;
        }

        MainForm F { get { return app.Main; } }

        void Steps()
        {
            var s = app.Settings;
            StartMenu.IgnoreExisting = false;
            StartMenu.ShortcutName = "InputLock self-test"; // so a real shortcut is never touched
            StartMenu.Remove();
            // Not the usual shortcuts, so this also works while a normal copy of InputLock is running.
            s.LockKeyboard = Combo('K'); s.LockMouse = Combo('M'); s.LockBoth = Combo('B');
            app.PauseHotkeys(true); app.PauseHotkeys(false);

            // ---- first start ----
            app.ShowMain();
            Pump(150);
            Size size = F.ClientSize;
            F.Go(new SetupPage(app, false));
            Pump(30);
            Check("setup: offers the Start menu, and fits without scrolling", Find<ToggleSwitch>().Count == 1 && Find<ToggleSwitch>()[0].Checked && F.Current.Height <= F.ClientSize.Height && !HasScroll());
            Check("setup: sidebar can't be used", F.Busy && !Nav(1) && !Nav(2) && !Nav(3));
            app.RequestLock(Scope.Keyboard);
            Check("setup: lock requests are ignored", app.Current == Scope.None);
            Fill("abc", "abc"); Click("Save and continue");
            Check("setup: short password refused", !s.HasPassword && F.Current is SetupPage);
            Fill("first-pass", "other"); Click("Save and continue");
            Check("setup: different passwords refused", !s.HasPassword);
            Fill("first-pass", "first-pass"); Click("Save and continue");
            Check("setup: a combo has to be chosen", !s.HasPassword);
            Chips()[0].TestPress(s.LockKeyboard); Click("Save and continue");
            Check("setup: a lock shortcut can't be the combo", !s.HasPassword);
            Check("setup: no shortcut before it's finished", !StartMenu.Exists);
            Chips()[0].TestPress(Combo('J')); Click("Save and continue");
            Check("setup: adds a Start menu shortcut to this app", StartMenu.Exists && string.Equals(StartMenu.Target(), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase));
            Check("setup: saves password and combo", s.VerifyPassword("first-pass") && s.Unlock.SameAs(Combo('J')) && F.Current is LockPage);
            Check("setup: written to disk", Settings.Load(s.FilePath).VerifyPassword("first-pass"));

            // ---- one window ----
            foreach (NavPage p in Enum.GetValues(typeof(NavPage)))
            {
                F.Open(p, true);
                Pump(30);
                Check("page " + p + " fits without scrolling", F.Current.Height <= F.ClientSize.Height && F.ClientSize == size && !HasScroll());
            }
            foreach (var p in new Page[] { new PasswordPage(app), new ComboPage(app), new ResetPage(app), new SetupPage(app, true), new LockCheckPage(app) })
            {
                F.Go(p);
                Pump(30);
                Check("page " + p.GetType().Name + " fits without scrolling", p.Height <= F.ClientSize.Height && !HasScroll());
            }
            int windows = 0;
            foreach (Form f in Application.OpenForms) if (f.Visible) windows++;
            Check("only one window is open", windows == 1);

            // ---- shortcuts ----
            F.Open(NavPage.Shortcuts, false);
            var chips = Chips();
            chips[0].TestPress(Combo('J'));
            Check("shortcut: can't be the unlock combo", chips[0].Value.SameAs(Combo('K')) && s.LockKeyboard.SameAs(Combo('K')));
            chips[0].TestPress(Combo('M'));
            Check("shortcut: can't be used twice", s.LockKeyboard.SameAs(Combo('K')));
            chips[0].TestPress(new Hotkey(0, 'L'));
            Check("shortcut: needs Ctrl, Alt or Win", s.LockKeyboard.SameAs(Combo('K')));
            chips[0].TestPress(Combo('L'));
            Check("shortcut: a new one is saved at once", Settings.Load(s.FilePath).LockKeyboard.SameAs(Combo('L')));
            Check("shortcut: recording ends by itself", !chips[0].Capturing);
            chips[0].TestPress(new Hotkey(0, 0x08));
            Check("shortcut: Backspace removes it", Settings.Load(s.FilePath).LockKeyboard.IsEmpty);
            chips[0].TestPress(Combo('K'));
            Native.RegisterHotKey(F.Handle, 50, Combo('P').Mods, 'P');
            chips[0].TestPress(Combo('P'));
            Check("shortcut: one used by another app is refused", s.LockKeyboard.SameAs(Combo('K')));
            Native.UnregisterHotKey(F.Handle, 50);
            KeyMessages(chips[0]);
            Check("shortcut: active again after recording", !IsFree(Combo('K')) && !IsFree(Combo('M')) && !IsFree(Combo('B')) && IsFree(Combo('L')));

            // ---- the real shortcut and the tray menu ----
            PressHotkey(2);
            Check("shortcut: locks the keyboard while a settings page is open", app.Current == Scope.Keyboard && F.Current is LockPage);
            Tray("Unlock");
            Check("tray menu: Unlock", app.Current == Scope.None);
            F.HideToTray();
            Tray("Settings\u2026");
            Check("tray menu: Settings opens in the same window", F.Visible && F.Current is ShortcutsPage);
            Tray("Lock keyboard + mouse");
            Check("tray menu: a full lock asks first", app.Current == Scope.None && F.Current is LockCheckPage);
            PressHotkey(2);
            Check("shortcut: ignored during the check", app.Current == Scope.None && F.Current is LockCheckPage);
            Click("Cancel");

            // ---- password ----
            F.Open(NavPage.Security, false);
            Click("Change\u2026");
            Fill("", "second-pass", "second-pass"); Click("Change password");
            Check("password: current one is required", s.VerifyPassword("first-pass"));
            Fill("wrong", "second-pass", "second-pass"); Click("Change password");
            Check("password: a wrong current one is refused", s.VerifyPassword("first-pass") && F.Current is PasswordPage);
            Fill("first-pass", "second-pass", "typo"); Click("Change password");
            Check("password: a typo in the repeat is refused", s.VerifyPassword("first-pass"));
            Fill("first-pass", "second-pass", "second-pass"); Click("Change password");
            Check("password: changed and saved", Settings.Load(s.FilePath).VerifyPassword("second-pass") && !s.VerifyPassword("first-pass") && F.Current is SecurityPage);

            // ---- unlock combo ----
            Click("Show or change\u2026");
            Check("combo: hidden until the password is typed", Chips().Count == 0);
            Fill("wrong"); Click("Continue");
            Check("combo: a wrong password shows nothing", Chips().Count == 0);
            Fill("second-pass"); Click("Continue");
            Check("combo: shown after the password", Chips().Count == 1 && Chips()[0].Value.SameAs(Combo('J')));
            Chips()[0].TestPress(Combo('Y')); Click("Cancel");
            Check("combo: Cancel keeps the old one", s.Unlock.SameAs(Combo('J')));
            Click("Show or change\u2026"); Fill("second-pass"); Click("Continue");
            Chips()[0].TestPress(Combo('Y')); Click("Save combo");
            Check("combo: changed and saved", Settings.Load(s.FilePath).Unlock.SameAs(Combo('Y')));

            // ---- keyboard lock ----
            F.Open(NavPage.Options, false);
            app.RequestLock(Scope.Keyboard);
            Pump(50);
            Check("keyboard lock: shows the Lock page with Unlock", app.Current == Scope.Keyboard && F.Current is LockPage && F.Visible && Button("Unlock keyboard") != null);
            Check("keyboard lock: other pages are closed off", !Nav(1) && !Nav(2) && !Nav(3));
            Click("Unlock keyboard");
            Check("keyboard lock: the button unlocks", app.Current == Scope.None && Nav(1));

            // ---- full lock ----
            app.RequestLock(Scope.Both);
            Check("full lock: asks first", app.Current == Scope.None && F.Current is LockCheckPage && !Button("Lock both now").Enabled);
            Chips()[0].TestPress(Combo('Q'));
            Check("full lock: a wrong combo isn't enough", !Button("Lock both now").Enabled);
            Fill("nope"); Click("Check");
            Check("full lock: a wrong password isn't enough", !Button("Lock both now").Enabled);
            Click("Cancel");
            Check("full lock: Cancel locks nothing", app.Current == Scope.None && F.Current is LockPage && F.Visible);
            app.RequestLock(Scope.Both);
            Chips()[0].TestPress(Combo('Y'));
            Check("full lock: the right combo is accepted", Button("Lock both now").Enabled);
            Click("Lock both now");
            Check("full lock: locks and hides the window", app.Current == Scope.Both && !F.Visible);
            app.Unlock("selftest");

            // ---- from the tray: keyboard locked, window hidden, then a full lock ----
            app.RequestLock(Scope.Keyboard);
            app.RequestLock(Scope.Both);
            Check("tray: keyboard is freed for the check", app.Current == Scope.None && F.Visible && F.TopMost && F.Current is LockCheckPage);
            Click("Cancel");
            Check("tray: Cancel locks the keyboard again and hides the window", app.Current == Scope.Keyboard && !F.Visible && !F.TopMost);
            app.RequestLock(Scope.Both);
            Fill("second-pass"); Click("Check"); Click("Lock both now");
            Check("tray: check passed, both locked", app.Current == Scope.Both && !F.Visible);
            app.Unlock("selftest");
            app.RequestLock(Scope.Keyboard);
            app.RequestLock(Scope.Both);
            F.Close();
            Check("tray: closing the check counts as Cancel", app.Current == Scope.Keyboard && !F.Visible && !app.Exiting);
            app.Unlock("selftest");

            // ---- automatic unlock ----
            app.ShowMain();
            s.AutoUnlockSeconds = 2;
            app.RequestLock(Scope.Keyboard);
            Check("timer: time left is known", app.SecondsLeft == 2);
            Pump(1200);
            Check("timer: still locked before the time is up", app.Current == Scope.Keyboard);
            Pump(1300);
            Check("timer: unlocks by itself", app.Current == Scope.None);
            var choice = Find<ChoiceButton>()[0];
            choice.Choose(300);
            Check("timer: a choice is saved at once", Settings.Load(s.FilePath).AutoUnlockSeconds == 300);
            choice.Choose(0);

            // ---- badge ----
            app.RequestLock(Scope.Keyboard);
            Pump(1500);
            Check("badge: full at first", app.Badge.Visible && !app.Badge.IsSmall);
            Pump(Overlay.FullMs - 1500 + 700);
            Check("badge: small after 3 seconds", app.Badge.IsSmall);
            app.Unlock("selftest");
            Check("badge: gone after unlocking", !app.Badge.Visible);
            app.RequestLock(Scope.Keyboard);
            Check("badge: full again on the next lock", app.Badge.Visible && !app.Badge.IsSmall);
            app.Unlock("selftest");

            // ---- start with Windows (under a test name, so a real entry is never touched) ----
            Autostart.EntryName = "InputLock self-test";
            Autostart.Create(@"C:\missing folder\InputLock.exe");
            Check("startup: entry is found", Autostart.Enabled);
            Autostart.RepairIfMoved(Application.ExecutablePath);
            Check("startup: entry follows a moved exe", AutostartCommand() == "\"" + Application.ExecutablePath + "\" --tray");
            Autostart.Remove();
            Check("startup: entry is removed", !Autostart.Enabled && AutostartCommand() == null);
            Autostart.EntryName = "InputLock";

            // ---- reset ----
            s.ShowBadge = false;
            F.Open(NavPage.Security, false);
            F.Go(new ResetPage(app));
            Click("Cancel");
            Check("reset: Cancel keeps the password", s.VerifyPassword("second-pass"));
            F.Go(new ResetPage(app));
            Check("reset: Enter doesn't trigger it", F.AcceptButton == null);
            Click("Reset and start again");
            Check("reset: erases everything and starts setup", !s.HasPassword && s.ShowBadge && s.Unlock.SameAs(new Settings().Unlock) && F.Current is SetupPage && !Settings.Load(s.FilePath).HasPassword);
            Check("setup: doesn't ask again if the shortcut is there", Find<ToggleSwitch>().Count == 0);
            Click("Later");
            StartMenu.Remove();
            app.RequestLock(Scope.Both);
            Check("no password: a full lock starts with setup", app.Current == Scope.None && F.Current is SetupPage);
            Find<ToggleSwitch>()[0].Checked = false;
            Fill("third-pass", "third-pass"); Chips()[0].TestPress(Combo('J')); Click("Save and continue");
            Check("no password: then goes on to the check", F.Current is LockCheckPage);
            Check("setup: switched off, no shortcut is made", !StartMenu.Exists);
            F.Close();
            Check("closing hides the window and goes back to Lock", !F.Visible && F.Current is LockPage);
        }

        /// <summary>
        /// Sends key messages to the shortcut box the way Windows does, so they pass through the window's own key
        /// handling. They go to that box only, never to another app.
        /// </summary>
        void KeyMessages(HotkeyChip chip)
        {
            const byte Ctrl = 0x11, Alt = 0x12, Shift = 0x10, Space = 0x20, L = (byte)'L';
            chip.Focus();
            Send(chip, Space, true); Send(chip, Space, true);
            Check("keys: Space starts recording", chip.Capturing && chip.Value.SameAs(Combo('K')));
            Check("keys: lock shortcuts pause while recording", IsFree(Combo('K')) && IsFree(Combo('M')) && IsFree(Combo('B')));
            Send(chip, Space, false);
            Send(chip, Ctrl, true); Send(chip, Alt, true); Send(chip, Shift, true); Send(chip, L, true); Send(chip, L, true);
            Check("keys: still recording while the keys are held", chip.Capturing && chip.Value.SameAs(Combo('L')));
            Send(chip, Ctrl, false); Send(chip, Alt, false); Send(chip, Shift, false); Send(chip, L, true); // L is still held and repeats alone
            Check("keys: letting go of Ctrl, Alt and Shift first changes nothing", chip.Value.SameAs(Combo('L')));
            Send(chip, L, false);
            Check("keys: recording ends once all keys are up", !chip.Capturing && app.Settings.LockKeyboard.SameAs(Combo('L')));
            Send(chip, Space, true); Send(chip, Space, false); Send(chip, 0x1B, true); Send(chip, 0x1B, false);
            Check("keys: Esc stops recording without a change", !chip.Capturing && chip.Value.SameAs(Combo('L')));
            SetKeyboardState(new byte[256]);
            chip.TestPress(Combo('K'));
        }

        readonly byte[] keys = new byte[256];

        void Send(Control c, byte vk, bool down)
        {
            keys[vk] = (byte)(down ? 0x80 : 0);
            SetKeyboardState(keys);
            PostMessage(c.Handle, down ? Native.WM_KEYDOWN : Native.WM_KEYUP, (IntPtr)vk, (IntPtr)(down ? 1 : unchecked((int)0xC0000001)));
            Application.DoEvents();
        }

        // ---------- helpers ----------

        static Hotkey Combo(char key) { return new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, key); }

        /// <summary>True if no app, this one included, has the combination registered.</summary>
        bool IsFree(Hotkey h)
        {
            if (!Native.RegisterHotKey(F.Handle, 51, h.Mods, h.Vk)) return false;
            Native.UnregisterHotKey(F.Handle, 51);
            return true;
        }

        /// <summary>What Windows sends when a lock shortcut is pressed (1 = both, 2 = keyboard, 3 = mouse).</summary>
        void PressHotkey(int id) { PostMessage(app.HotkeyHandle, Native.WM_HOTKEY, (IntPtr)id, IntPtr.Zero); Pump(50); }

        void Tray(string text)
        {
            foreach (ToolStripItem i in app.TrayMenu.Items) if (i.Text == text) { i.Enabled = true; i.PerformClick(); }
            Pump(50);
        }

        static string AutostartCommand()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                return k.GetValue(Autostart.EntryName) as string;
        }

        bool Nav(int i) { return ((NavBar)F.Controls[0]).Items[i].Enabled; }
        bool HasScroll() { return ((ScrollHost)F.Controls[1]).VerticalScroll.Visible; }

        List<T> Find<T>() where T : Control
        {
            var found = new List<T>();
            Collect(F.Current, found);
            return found;
        }

        static void Collect<T>(Control parent, List<T> found) where T : Control
        {
            foreach (Control c in parent.Controls)
            {
                var t = c as T;
                if (t != null) found.Add(t);
                Collect(c, found);
            }
        }

        List<HotkeyChip> Chips() { return Find<HotkeyChip>(); }

        FluentButton Button(string text) { return Find<FluentButton>().Find(b => b.Text == text && b.Visible); }

        void Fill(params string[] values)
        {
            var fields = Find<FieldBox>();
            for (int i = 0; i < values.Length; i++) fields[i].Box.Text = values[i];
        }

        void Click(string text)
        {
            var b = Button(text);
            if (b == null) { Check("button \"" + text + "\" exists", false); return; }
            b.PerformClick();
            Pump(20);
        }

        static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (sw.ElapsedMilliseconds < ms);
        }

        void Check(string name, bool ok)
        {
            lines.Add((ok ? "PASS  " : "FAIL  ") + name);
            if (!ok) failed++;
        }

        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    }
}
#endif
