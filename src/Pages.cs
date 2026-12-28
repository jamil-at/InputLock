using System;
using System.Windows.Forms;

namespace InputLock
{
    /// <summary>Base for the pages shown inside the main window.</summary>
    abstract class Page : Stack
    {
        protected readonly App app;
        public readonly NavPage Nav;
        /// <summary>The page has to be finished or cancelled before anything else can be done.</summary>
        public bool Modal;
        /// <summary>Buttons pressed by Enter and Esc.</summary>
        public FluentButton Accept, Dismiss;
        public Control FirstFocus;

        protected Page(App a, NavPage nav)
        {
            app = a;
            Nav = nav;
            BackColor = Theme.Window;
            Padding = new Padding(Theme.S(24), Theme.S(18), Theme.S(24), Theme.S(18));
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            if (e.Control.Margin == new Padding(3)) e.Control.Margin = Padding.Empty; // drop the WinForms default, so edges line up
            base.OnControlAdded(e);
        }

        public virtual void RefreshState() { }
        public virtual void Cancel() { app.Main.GoHome(); }

        protected void AddTitle(string text) { Controls.Add(new TextBlock(text, Theme.Title, Theme.Text) { Margin = new Padding(0, 0, 0, Theme.S(12)) }); }
        protected void AddBody(string text) { Controls.Add(new TextBlock(text, Theme.Body, Theme.Sub) { Margin = new Padding(0, Theme.S(-6), 0, Theme.S(14)) }); }
        protected TextBlock AddNote(string text)
        {
            var t = new TextBlock(text, Theme.Small, Theme.Sub) { Margin = new Padding(Theme.S(2), Theme.S(10), Theme.S(2), 0) };
            Controls.Add(t);
            return t;
        }

        /// <summary>The page's main button and a cancel button, aligned right.</summary>
        protected void AddButtons(string accept, Action onAccept, string dismiss)
        {
            var row = new Row(RowAlign.Right) { Margin = new Padding(0, Theme.S(16), 0, 0) };
            Accept = new FluentButton(accept, ButtonKind.Primary, null) { Height = Theme.S(36) };
            Accept.Click += delegate { onAccept(); };
            Dismiss = new FluentButton(dismiss, ButtonKind.Secondary, null) { Height = Theme.S(36) };
            Dismiss.Width = Math.Max(Dismiss.Width, Theme.S(96));
            Dismiss.Click += delegate { Cancel(); };
            row.Controls.Add(Accept);
            row.Controls.Add(Dismiss);
            Controls.Add(row);
        }

        protected HotkeyChip Chip(Hotkey value, bool allowClear, string placeholder)
        {
            var c = new HotkeyChip { Value = value, AllowClear = allowClear, Placeholder = placeholder };
            c.CaptureChanged += on => app.PauseHotkeys(on); // so a shortcut that is already in use can be pressed into the box
            return c;
        }
    }

    /// <summary>One line below a card that says what went wrong or what was saved.</summary>
    class StatusLine : TextBlock
    {
        public StatusLine() : base(" ", Theme.Small, Theme.Sub) { Margin = new Padding(Theme.S(2), Theme.S(10), Theme.S(2), 0); }

        public void Bad(string text) { ForeColor = Theme.Bad; Text = text; }
        public void Good(string text) { ForeColor = Theme.Good; Text = "\u2713  " + text; }
    }

    // ---------- Lock ----------

    class LockPage : Page
    {
        readonly AppHeader header;
        readonly OptionList options;
        readonly Stack timerCard;
        readonly ChoiceButton timer;
        readonly FluentButton bUnlock;
        readonly TextBlock unlockHint, hint;

        public LockPage(App a) : base(a, NavPage.Lock)
        {
            header = new AppHeader { Margin = new Padding(0, 0, 0, Theme.S(18)) };
            Controls.Add(header);

            options = new OptionList();
            options.Items.Add(new OptionList.Item { Glyph = Theme.GKeyboard, Text = "Lock keyboard", Click = () => app.RequestLock(Scope.Keyboard) });
            options.Items.Add(new OptionList.Item { Glyph = Theme.GMouse, Text = "Lock mouse and touchpad", Click = () => app.RequestLock(Scope.Mouse) });
            options.Items.Add(new OptionList.Item { Glyph = Theme.GBoth, Text = "Lock keyboard and mouse", Click = () => app.RequestLock(Scope.Both) });
            Controls.Add(options);

            timerCard = Stack.Card();
            timerCard.Margin = new Padding(0, Theme.S(12), 0, 0);
            timer = new ChoiceButton(Theme.S(150));
            timer.Add(0, "Never");
            int saved = app.Settings.AutoUnlockSeconds;
            bool listed = saved == 0;
            foreach (int seconds in new[] { 60, 120, 300, 600 })
            {
                timer.Add(seconds, "After " + App.Duration(seconds));
                listed |= seconds == saved;
            }
            if (!listed) timer.Add(saved, "After " + App.Duration(saved)); // set by hand in settings.ini
            timer.Value = saved;
            timer.ValueChanged += delegate { app.Settings.AutoUnlockSeconds = timer.Value; app.SaveSettings(); };
            timerCard.Controls.Add(new SettingRow(Theme.GTimer, "Unlock automatically", timer, false));
            Controls.Add(timerCard);

            bUnlock = new FluentButton("Unlock keyboard", ButtonKind.Success, Theme.GUnlock) { Height = Theme.S(44), Margin = new Padding(0, Theme.S(16), 0, 0) };
            bUnlock.Click += delegate { app.Unlock("button"); };
            Controls.Add(bUnlock);
            unlockHint = new TextBlock("Your mouse still works.", Theme.Small, Theme.Sub) { Center = true, Margin = new Padding(0, Theme.S(8), 0, 0) };
            Controls.Add(unlockHint);

            hint = AddNote("");
            FirstFocus = options;
            RefreshState();
        }

        public override void RefreshState()
        {
            var s = app.Settings;
            Scope cur = app.Current;
            header.Locked = cur != Scope.None;
            header.Status = cur == Scope.None ? "Unlocked" : cur == Scope.Keyboard ? "Keyboard locked"
                          : cur == Scope.Mouse ? "Mouse and touchpad locked" : "Keyboard and mouse locked";
            header.Invalidate();

            options.Items[0].Keys = s.LockKeyboard;
            options.Items[1].Keys = s.LockMouse;
            options.Items[2].Keys = s.LockBoth;
            options.Items[0].Enabled = cur == Scope.None;
            options.Items[1].Enabled = cur == Scope.None;
            options.Items[2].Enabled = cur == Scope.None || cur == Scope.Keyboard;
            options.Invalidate();

            bUnlock.Visible = cur != Scope.None;
            bUnlock.Text = cur == Scope.Keyboard ? "Unlock keyboard" : "Unlock";
            unlockHint.Visible = cur == Scope.Keyboard;
            timerCard.Visible = hint.Visible = cur == Scope.None;
            hint.Text = s.HasPassword
                ? "A full lock is undone with your secret unlock combo, or by typing your password and pressing Enter. Ctrl+Alt+Del always works as an emergency exit."
                : "You haven't set a password yet. Until you do (under Security), " + s.Unlock + " unlocks everything.";
            Tick();
            PerformLayout();
        }

        /// <summary>Updates the time left. Shown here only, never on the badge.</summary>
        public void Tick()
        {
            int left = app.SecondsLeft;
            string t = "Your mouse still works." + (left > 0 ? " Unlocks by itself in " + (left / 60) + ":" + (left % 60).ToString("00") + "." : "");
            if (unlockHint.Text != t) unlockHint.Text = t;
        }
    }

    // ---------- Shortcuts ----------

    class ShortcutsPage : Page
    {
        readonly StatusLine status = new StatusLine();

        public ShortcutsPage(App a) : base(a, NavPage.Shortcuts)
        {
            var s = app.Settings;
            AddTitle("Shortcuts");
            var card = Stack.Card();
            card.Controls.Add(LockRow(Theme.GKeyboard, "Lock keyboard", s.LockKeyboard, h => s.LockKeyboard = h, false));
            card.Controls.Add(LockRow(Theme.GMouse, "Lock mouse and touchpad", s.LockMouse, h => s.LockMouse = h, true));
            card.Controls.Add(LockRow(Theme.GBoth, "Lock keyboard and mouse", s.LockBoth, h => s.LockBoth = h, true));
            Controls.Add(card);
            AddNote("Click a shortcut, then press the new keys. It's saved straight away. Backspace removes a shortcut. " +
                    "Your secret unlock combo is under Security.");
            Controls.Add(status);
        }

        SettingRow LockRow(string glyph, string label, Hotkey value, Action<Hotkey> save, bool separator)
        {
            Hotkey old = value;
            var chip = Chip(value, true, "None");
            chip.ValueChanged += delegate
            {
                if (chip.Value.SameAs(old)) { status.Text = " "; return; }
                string error = app.CheckLockShortcut(chip.Value, old);
                if (error != null) { chip.Value = old; status.Bad(error); return; }
                old = chip.Value;
                save(old);
                if (app.SaveSettings()) status.Good(old.IsEmpty ? "\u201C" + label + "\u201D has no shortcut now." : "Saved: " + old + ".");
            };
            return new SettingRow(glyph, label, chip, separator);
        }
    }

    // ---------- Security ----------

    class SecurityPage : Page
    {
        public SecurityPage(App a, string done) : base(a, NavPage.Security)
        {
            var s = app.Settings;
            AddTitle("Security");
            var card = Stack.Card();
            var bPw = RowButton(s.HasPassword ? "Change\u2026" : "Set up\u2026");
            bPw.Click += delegate { app.Main.Go(app.Settings.HasPassword ? (Page)new PasswordPage(app) : new SetupPage(app, false)); };
            card.Controls.Add(new SettingRow(Theme.GShield, "Password", bPw, false));
            var bCombo = RowButton(s.HasPassword ? "Show or change\u2026" : "Set up\u2026");
            bCombo.Click += delegate { app.Main.Go(app.Settings.HasPassword ? (Page)new ComboPage(app) : new SetupPage(app, false)); };
            card.Controls.Add(new SettingRow(Theme.GKey, "Secret unlock combo", bCombo, true));
            var tTest = new ToggleSwitch(s.TestBeforeBoth);
            tTest.CheckedChanged += delegate { app.Settings.TestBeforeBoth = tTest.Checked; app.SaveSettings(); };
            card.Controls.Add(new SettingRow(Theme.GCheck, "Check that I remember before a full lock", tTest, true));
            Controls.Add(card);

            if (done != null)
            {
                var status = new StatusLine();
                status.Good(done);
                Controls.Add(status);
            }

            if (s.HasPassword)
            {
                AddNote("Your current password is needed to change the password, and to see or change the combo.");
                var forgot = new LinkText("Forgot your password?") { Margin = new Padding(Theme.S(2), Theme.S(8), 0, 0) };
                forgot.Click += delegate { app.Main.Go(new ResetPage(app)); };
                Controls.Add(forgot);
            }
        }

        static FluentButton RowButton(string text) { return new FluentButton(text, ButtonKind.Secondary, null) { Height = Theme.S(32) }; }
    }

    /// <summary>A page reached from Security. Cancel goes back there.</summary>
    abstract class SecuritySubPage : Page
    {
        protected readonly StatusLine Status = new StatusLine();

        protected SecuritySubPage(App a) : base(a, NavPage.Security) { }

        public override void Cancel() { app.Main.Go(new SecurityPage(app, null)); }

        protected void Fail(FieldBox field, string text)
        {
            Status.Bad(text);
            field.State = FieldState.Bad;
            field.Box.Focus();
            field.Box.SelectAll();
        }

        protected bool IsCurrentPassword(FieldBox field)
        {
            if (field.Box.Text.Length == 0) { Fail(field, "Type your current password first."); return false; }
            Cursor = Cursors.WaitCursor; // hashing takes a moment on purpose
            bool ok = app.Settings.VerifyPassword(field.Box.Text);
            Cursor = Cursors.Default;
            if (!ok) Fail(field, "That's not your current password.");
            return ok;
        }

        protected bool IsGoodNewPassword(FieldBox pw, FieldBox repeat)
        {
            if (pw.Box.Text.Length < 4) { Fail(pw, "Choose a password with at least 4 characters."); return false; }
            if (pw.Box.Text != repeat.Box.Text) { Fail(repeat, "The two passwords don't match."); return false; }
            return true;
        }
    }

    class PasswordPage : SecuritySubPage
    {
        readonly FieldBox current = new FieldBox(true), pw = new FieldBox(true), repeat = new FieldBox(true);

        public PasswordPage(App a) : base(a)
        {
            AddTitle("Change password");
            var c1 = Stack.Card();
            c1.Controls.Add(new SettingRow(Theme.GShield, "Current password", current, false));
            Controls.Add(c1);
            var c2 = Stack.Card();
            c2.Margin = new Padding(0, Theme.S(12), 0, 0);
            c2.Controls.Add(new SettingRow(Theme.GShield, "New password", pw, false));
            c2.Controls.Add(new SettingRow(Theme.GShield, "Repeat password", repeat, true));
            Controls.Add(c2);
            Controls.Add(Status);
            AddButtons("Change password", Save, "Cancel");
            FirstFocus = current.Box;
        }

        void Save()
        {
            if (!IsCurrentPassword(current) || !IsGoodNewPassword(pw, repeat)) return;
            app.Settings.SetPassword(pw.Box.Text);
            bool saved = app.SaveSettings();
            app.Main.Go(new SecurityPage(app, saved ? "Password changed." : null));
        }
    }

    /// <summary>Shows and changes the unlock combo, but only after the password was typed.</summary>
    class ComboPage : SecuritySubPage
    {
        readonly FieldBox current = new FieldBox(true);
        HotkeyChip chip;

        public ComboPage(App a) : base(a) { AskPassword(); }

        void AskPassword()
        {
            AddTitle("Secret unlock combo");
            AddBody("Type your password to see or change the combo.");
            var card = Stack.Card();
            card.Controls.Add(new SettingRow(Theme.GShield, "Current password", current, false));
            Controls.Add(card);
            Controls.Add(Status);
            AddButtons("Continue", delegate { if (IsCurrentPassword(current)) app.Main.Go(new ComboPage(app, true)); }, "Cancel");
            FirstFocus = current.Box;
        }

        ComboPage(App a, bool verified) : base(a)
        {
            AddTitle("Secret unlock combo");
            AddBody("Pressing these keys unlocks everything. Click the box to record a new combo.");
            var card = Stack.Card();
            chip = Chip(app.Settings.Unlock, false, "Required");
            card.Controls.Add(new SettingRow(Theme.GKey, "Unlock combo", chip, false));
            Controls.Add(card);
            Controls.Add(Status);
            AddButtons("Save combo", Save, "Cancel");
        }

        void Save()
        {
            string error = app.CheckUnlockCombo(chip.Value);
            if (error != null) { Status.Bad(error); return; }
            app.Settings.Unlock = chip.Value;
            bool saved = app.SaveSettings();
            app.Main.Go(new SecurityPage(app, saved ? "Unlock combo saved." : null));
        }
    }

    /// <summary>First start, and after a reset: choose a password, a personal unlock combo and a Start menu shortcut.</summary>
    class SetupPage : SecuritySubPage
    {
        readonly FieldBox pw = new FieldBox(true), repeat = new FieldBox(true);
        readonly HotkeyChip chip;
        readonly ToggleSwitch startMenu; // null if the shortcut is already there
        readonly bool forFullLock;

        public SetupPage(App a, bool forFullLock) : base(a)
        {
            this.forFullLock = forFullLock;
            Modal = true;
            AddTitle(forFullLock ? "Set up unlocking first" : "Welcome to InputLock");
            AddBody("Choose how you unlock when everything is locked: press your secret combo, or type your password and press Enter.");
            var card = Stack.Card();
            card.Controls.Add(new SettingRow(Theme.GShield, "Password", pw, false));
            card.Controls.Add(new SettingRow(Theme.GShield, "Repeat password", repeat, true));
            chip = Chip(Hotkey.None, false, "Click, then press keys");
            chip.Width = pw.Width;
            card.Controls.Add(new SettingRow(Theme.GKey, "Unlock combo", chip, true));
            if (!StartMenu.Exists)
            {
                startMenu = new ToggleSwitch(true);
                card.Controls.Add(new SettingRow(Theme.GPin, "Show in the Start menu", startMenu, true));
            }
            Controls.Add(card);
            AddNote("For the combo, use Ctrl, Alt or Win plus another key.");
            Controls.Add(Status);
            AddButtons("Save and continue", Save, forFullLock ? "Cancel" : "Later");
            FirstFocus = pw.Box;
        }

        public override void Cancel()
        {
            if (forFullLock) app.CancelFullLock();
            else app.Main.GoHome();
        }

        void Save()
        {
            if (!IsGoodNewPassword(pw, repeat)) return;
            string error = chip.Value.IsEmpty ? "Choose an unlock combo too: click the box, then press the keys." : app.CheckUnlockCombo(chip.Value);
            if (error != null) { Status.Bad(error); return; }
            if (startMenu != null && startMenu.Checked)
            {
                try { StartMenu.Create(Application.ExecutablePath); }
                catch (Exception ex)
                {
                    startMenu.Checked = false; // so saving again goes on without it
                    Status.Bad("Couldn't add InputLock to the Start menu. Save again to go on without it. " + ex.Message);
                    return;
                }
            }
            app.Settings.SetPassword(pw.Box.Text);
            app.Settings.Unlock = chip.Value;
            app.SaveSettings();
            if (forFullLock) app.ContinueFullLock();
            else app.Main.GoHome();
        }
    }

    class ResetPage : SecuritySubPage
    {
        public ResetPage(App a) : base(a)
        {
            var head = new IconHeader(Theme.GWarning, Theme.Bad, Theme.BadBg, "Reset InputLock?",
                "A forgotten password can't be recovered, only replaced. Resetting erases your password, unlock combo, shortcuts " +
                "and options, then starts setup again.");
            Controls.Add(head);
            AddButtons("Reset and start again", Reset, "Cancel");
            Accept = null; // Enter must not reset by accident
        }

        void Reset()
        {
            app.Settings.Reset();
            app.SaveSettings();
            app.Main.Go(new SetupPage(app, false));
        }
    }

    // ---------- Options ----------

    class OptionsPage : Page
    {
        readonly StatusLine status = new StatusLine();

        public OptionsPage(App a) : base(a, NavPage.Options)
        {
            var s = app.Settings;
            AddTitle("Options");
            var card = Stack.Card();
            card.Controls.Add(Toggle(Theme.GView, "Show the locked badge on screen", s.ShowBadge, false, on => { app.Settings.ShowBadge = on; return app.SaveSettings(); }));
            card.Controls.Add(Toggle(Theme.GMouse, "Switch off the touchpad during a mouse lock", s.DisableTouchpad, true, on => { app.Settings.DisableTouchpad = on; return app.SaveSettings(); }));
            card.Controls.Add(Toggle(Theme.GPower, "Start with Windows, in the tray", Autostart.Enabled, true, SetAutostart));
            card.Controls.Add(Toggle(Theme.GPin, "Show in the Start menu", StartMenu.Exists, true, SetStartMenu));
            Controls.Add(card);
            var v = typeof(App).Assembly.GetName().Version;
            AddNote("InputLock " + v.Major + "." + v.Minor + "." + v.Build);
            Controls.Add(status);
        }

        /// <summary>A switch that applies at once, and flips back if that didn't work.</summary>
        SettingRow Toggle(string glyph, string label, bool on, bool separator, Func<bool, bool> apply)
        {
            var t = new ToggleSwitch(on);
            bool reverting = false;
            t.CheckedChanged += delegate
            {
                if (reverting) return;
                status.Text = " ";
                if (apply(t.Checked)) return;
                reverting = true;
                t.Checked = !t.Checked;
                reverting = false;
            };
            return new SettingRow(glyph, label, t, separator);
        }

        bool SetAutostart(bool on)
        {
            try
            {
                if (!on) { Autostart.Remove(); return true; }
                if (Autostart.BlockedByWindows)
                {
                    status.Bad("Windows has InputLock switched off at startup. Turn it on in Windows Settings > Apps > Startup.");
                    return false;
                }
                Autostart.Create(Application.ExecutablePath);
                status.Good("Your lock shortcuts will work as soon as you sign in.");
                return true;
            }
            catch (Exception ex) { status.Bad("Couldn't change the startup setting. " + ex.Message); return false; }
        }

        bool SetStartMenu(bool on)
        {
            try
            {
                if (on) { StartMenu.Create(Application.ExecutablePath); status.Good("Search for \u201CInputLock\u201D in Start."); }
                else StartMenu.Remove();
                return true;
            }
            catch (Exception ex) { status.Bad("Couldn't change the Start menu shortcut. " + ex.Message); return false; }
        }
    }

    // ---------- Check before a full lock ----------

    /// <summary>Warning shown before a full lock. You must prove you remember the combo or the password.</summary>
    class LockCheckPage : Page
    {
        readonly FieldBox pw = new FieldBox(true) { Height = Theme.S(34) };
        readonly HotkeyChip combo;
        readonly StatusLine result = new StatusLine();
        readonly FluentButton bLock;
        readonly CheckBox cSkip;
        bool verified;

        public LockCheckPage(App a) : base(a, NavPage.Lock)
        {
            Modal = true;
            Controls.Add(new IconHeader(Theme.GWarning, Theme.Bad, Theme.BadBg, "Everything will stop responding",
                "To unlock, press your secret combo, or type your password and press Enter. Nothing appears on screen while you type. " +
                "Ctrl+Alt+Del always works as an emergency exit."));

            Controls.Add(new TextBlock("Prove you remember: type your password", Theme.SmallStrong, Theme.Text) { Margin = new Padding(0, Theme.S(16), 0, Theme.S(6)) });
            var pwRow = new Row(RowAlign.FillFirst);
            pw.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter && !verified) { e.SuppressKeyPress = true; CheckPassword(); } };
            var bCheck = new FluentButton("Check", ButtonKind.Secondary, null) { Height = Theme.S(34) };
            bCheck.Width = Math.Max(bCheck.Width, Theme.S(84));
            bCheck.Click += delegate { CheckPassword(); };
            pwRow.Controls.Add(pw);
            pwRow.Controls.Add(bCheck);
            Controls.Add(pwRow);

            Controls.Add(new TextBlock("or press your unlock combo", Theme.SmallStrong, Theme.Text) { Margin = new Padding(0, Theme.S(12), 0, Theme.S(6)) });
            combo = Chip(Hotkey.None, false, "Click here, then press your combo");
            combo.KeepCapturing = true;
            combo.Height = Theme.S(34);
            combo.ValueChanged += delegate { CheckCombo(); };
            Controls.Add(combo);

            Controls.Add(result);
            var forgot = new LinkText("Forgot both? Reset InputLock") { Margin = new Padding(Theme.S(2), Theme.S(4), 0, 0) };
            forgot.Click += delegate { app.AbandonFullLock(); app.Main.Go(new ResetPage(app)); };
            Controls.Add(forgot);

            cSkip = new CheckBox { Text = "Don't ask again until InputLock restarts", Font = Theme.Small, ForeColor = Theme.Sub, Height = Theme.S(24), Margin = new Padding(Theme.S(2), Theme.S(8), 0, 0) };
            Controls.Add(cSkip);

            var buttons = new Row(RowAlign.FillFirst) { Margin = new Padding(0, Theme.S(12), 0, 0) };
            bLock = new FluentButton("Lock both now", ButtonKind.Primary, Theme.GLock) { Height = Theme.S(36), Enabled = false };
            bLock.Click += delegate { app.ConfirmFullLock(cSkip.Checked); };
            Dismiss = new FluentButton("Cancel", ButtonKind.Secondary, null) { Height = Theme.S(36) };
            Dismiss.Width = Math.Max(Dismiss.Width, Theme.S(96));
            Dismiss.Click += delegate { Cancel(); };
            buttons.Controls.Add(bLock);
            buttons.Controls.Add(Dismiss);
            Controls.Add(buttons);
            FirstFocus = pw.Box;
        }

        public override void Cancel() { app.CancelFullLock(); }

        void CheckPassword()
        {
            if (verified) return;
            if (pw.Box.Text.Length == 0) { result.Bad("Type your password first."); pw.Box.Focus(); return; }
            Cursor = Cursors.WaitCursor;
            bool ok = app.Settings.VerifyPassword(pw.Box.Text);
            Cursor = Cursors.Default;
            if (ok) { pw.State = FieldState.Good; Verified(); return; }
            pw.State = FieldState.Bad;
            result.Bad("That's not your password. Try again.");
            pw.Box.SelectAll();
            pw.Box.Focus();
        }

        void CheckCombo()
        {
            if (verified) return;
            if (combo.Value.SameAs(app.Settings.Unlock)) Verified();
            else result.Bad("That's not your unlock combo. Try again.");
        }

        void Verified()
        {
            verified = true;
            result.Good("Verified. You're ready to lock.");
            bLock.Enabled = true;
            var f = FindForm();
            if (f != null) f.AcceptButton = bLock;
            bLock.Focus();
        }
    }
}
