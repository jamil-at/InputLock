using System;
using System.Drawing;
using System.Windows.Forms;

namespace InputLock
{
    class MainForm : FluentForm
    {
        readonly App app;
        readonly AppHeader header;
        readonly OptionList options;
        readonly FluentButton bUnlock, bStart;
        readonly TextBlock unlockHint, hint;
        readonly Row footer;
        readonly ToolTip tips = new ToolTip { InitialDelay = 400, ReshowDelay = 200, AutoPopDelay = 8000 };

        public MainForm(App a) : base(Theme.S(440), new Padding(Theme.S(24), Theme.S(18), Theme.S(24), Theme.S(16)))
        {
            app = a;
            Text = "InputLock";
            Icon = a.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            header = new AppHeader { Margin = new Padding(0, 0, 0, Theme.S(20)) };
            Root.Controls.Add(header);

            Root.Controls.Add(new TextBlock("Lock", Theme.SmallStrong, Theme.Sub) { Margin = new Padding(Theme.S(2), 0, 0, Theme.S(6)) });

            options = new OptionList();
            options.Items.Add(new OptionList.Item { Glyph = Theme.GKeyboard, Text = "Lock keyboard", Click = () => app.RequestLock(Scope.Keyboard) });
            options.Items.Add(new OptionList.Item { Glyph = Theme.GMouse, Text = "Lock mouse and touchpad", Click = () => app.RequestLock(Scope.Mouse) });
            options.Items.Add(new OptionList.Item { Glyph = Theme.GBoth, Text = "Lock keyboard and mouse", Click = () => app.RequestLock(Scope.Both) });
            Root.Controls.Add(options);

            bUnlock = new FluentButton("Unlock keyboard", ButtonKind.Success, Theme.GUnlock) { Height = Theme.S(44), Margin = new Padding(0, Theme.S(16), 0, 0) };
            bUnlock.Click += delegate { app.Unlock("button"); };
            Root.Controls.Add(bUnlock);
            unlockHint = new TextBlock("Your mouse still works.", Theme.Small, Theme.Sub) { Center = true, Margin = new Padding(0, Theme.S(8), 0, 0) };
            Root.Controls.Add(unlockHint);

            hint = new TextBlock("A full lock is undone with your secret unlock combo, or by typing your password and pressing Enter. " +
                                 "Ctrl+Alt+Del always works as an emergency exit.", Theme.Small, Theme.Sub)
            { Margin = new Padding(Theme.S(2), Theme.S(12), Theme.S(2), 0) };
            Root.Controls.Add(hint);

            footer = new Row(RowAlign.SpreadLast) { Gap = Theme.S(4), Margin = new Padding(Theme.S(-8), Theme.S(14), Theme.S(-8), 0) };
            var bSettings = new FluentButton("Settings", ButtonKind.Ghost, Theme.GSettings);
            bSettings.Click += delegate { app.OpenSettings(false); };
            bStart = new FluentButton("Add to Start menu", ButtonKind.Ghost, Theme.GPin);
            bStart.Click += delegate { app.ToggleStartMenu(); };
            var bHide = new FluentButton("Hide", ButtonKind.Ghost, Theme.GHide);
            bHide.Click += delegate { Hide(); app.NotifyStillRunning(); };
            tips.SetToolTip(bHide, "Hide to the system tray");
            footer.Controls.Add(bSettings);
            footer.Controls.Add(bStart);
            footer.Controls.Add(bHide);
            Root.Controls.Add(footer);

            RefreshState();
            FinishLayout();
        }

        public void RefreshState()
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

            bool kbLocked = cur == Scope.Keyboard;
            bUnlock.Visible = cur != Scope.None;
            bUnlock.Text = kbLocked ? "Unlock keyboard" : "Unlock";
            unlockHint.Visible = kbLocked;
            hint.Visible = cur == Scope.None;

            bStart.Text = StartMenu.Exists ? "Remove from Start menu" : "Add to Start menu";
            bStart.FitWidth();
            footer.PerformLayout();
            Root.PerformLayout();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !app.Exiting)
            {
                e.Cancel = true;
                Hide();
                app.NotifyStillRunning();
                return;
            }
            base.OnFormClosing(e);
        }
    }

    class SettingsForm : FluentForm
    {
        readonly Settings s;
        readonly Func<Hotkey, bool> canRegister;
        readonly HotkeyChip hBoth, hKb, hMs, hUnlock;
        readonly FieldBox pw1, pw2;
        readonly ToggleSwitch tBadge, tTouch, tTest;
        readonly FluentButton save;

        public SettingsForm(Settings settings, bool firstRun, Icon icon, Func<Hotkey, bool> canRegister)
            : base(Theme.S(500), new Padding(Theme.S(24), Theme.S(18), Theme.S(24), Theme.S(20)))
        {
            s = settings;
            this.canRegister = canRegister;
            Text = firstRun ? "Welcome to InputLock" : "InputLock settings";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            Root.Controls.Add(new TextBlock(firstRun ? "Welcome to InputLock" : "Settings", Theme.Title, Theme.Text));
            if (firstRun)
                Root.Controls.Add(new TextBlock("Choose a password first. When the keyboard and mouse are both locked, you unlock by " +
                    "pressing your secret combo or by typing this password and pressing Enter. You can change everything later.",
                    Theme.Body, Theme.Sub) { Margin = new Padding(0, Theme.S(4), 0, 0) });

            Root.Controls.Add(Caption("Shortcuts"));
            var c1 = Stack.Card();
            hBoth = Chip(s.LockBoth, true);
            hKb = Chip(s.LockKeyboard, true);
            hMs = Chip(s.LockMouse, true);
            hUnlock = Chip(s.Unlock, false);
            c1.Controls.Add(new SettingRow(Theme.GBoth, "Lock keyboard and mouse", hBoth, false));
            c1.Controls.Add(new SettingRow(Theme.GKeyboard, "Lock keyboard", hKb, true));
            c1.Controls.Add(new SettingRow(Theme.GMouse, "Lock mouse and touchpad", hMs, true));
            c1.Controls.Add(new SettingRow(Theme.GKey, "Secret unlock combo", hUnlock, true));
            Root.Controls.Add(c1);
            Root.Controls.Add(Note("Click a shortcut, then press the new keys. Backspace clears a lock shortcut."));

            Root.Controls.Add(Caption("Password"));
            var c2 = Stack.Card();
            pw1 = new FieldBox(true);
            pw2 = new FieldBox(true);
            c2.Controls.Add(new SettingRow(Theme.GShield, s.HasPassword ? "New password" : "Password", pw1, false));
            c2.Controls.Add(new SettingRow(Theme.GShield, "Repeat password", pw2, true));
            Root.Controls.Add(c2);
            if (s.HasPassword) Root.Controls.Add(Note("Leave blank to keep your current password."));

            Root.Controls.Add(Caption("Options"));
            var c3 = Stack.Card();
            tBadge = new ToggleSwitch(s.ShowBadge);
            tTouch = new ToggleSwitch(s.DisableTouchpad);
            tTest = new ToggleSwitch(s.TestBeforeBoth);
            c3.Controls.Add(new SettingRow(Theme.GView, "Show the locked badge on screen", tBadge, false));
            c3.Controls.Add(new SettingRow(Theme.GMouse, "Switch off the touchpad during a mouse lock", tTouch, true));
            c3.Controls.Add(new SettingRow(Theme.GCheck, "Check that I remember before a full lock", tTest, true));
            Root.Controls.Add(c3);

            var buttons = new Row(RowAlign.Right) { Margin = new Padding(0, Theme.S(22), 0, 0) };
            save = new FluentButton(firstRun ? "Save and continue" : "Save", ButtonKind.Primary, null) { Height = Theme.S(36) };
            save.Width = Math.Max(save.Width, Theme.S(110));
            save.Click += delegate { OnSave(); };
            var cancel = new FluentButton(firstRun ? "Later" : "Cancel", ButtonKind.Secondary, null) { Height = Theme.S(36), DialogResult = DialogResult.Cancel };
            cancel.Width = Math.Max(cancel.Width, Theme.S(96));
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            Root.Controls.Add(buttons);

            AcceptButton = save;
            CancelButton = cancel;
            Shown += delegate { ActiveControl = firstRun ? (Control)pw1.Box : save; };
            FinishLayout();
        }

        static TextBlock Caption(string text)
        {
            return new TextBlock(text, Theme.SmallStrong, Theme.Text) { Margin = new Padding(Theme.S(2), Theme.S(18), 0, Theme.S(6)) };
        }

        static TextBlock Note(string text)
        {
            return new TextBlock(text, Theme.Small, Theme.Sub) { Margin = new Padding(Theme.S(2), Theme.S(6), 0, 0) };
        }

        static HotkeyChip Chip(Hotkey value, bool allowClear)
        {
            return new HotkeyChip { Value = value, AllowClear = allowClear, Placeholder = allowClear ? "None" : "Required" };
        }

        void Fail(string msg, Control focus)
        {
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (focus != null) focus.Focus();
        }

        void OnSave()
        {
            Hotkey both = hBoth.Value, kb = hKb.Value, ms = hMs.Value, un = hUnlock.Value;

            if (un.IsEmpty || !un.HasStrongModifier)
            {
                Fail("The unlock combo needs Ctrl, Alt or Win plus another key, for example Ctrl + Alt + U.", hUnlock);
                return;
            }
            var named = new[] { Tuple.Create("Lock keyboard and mouse", both, (Control)hBoth),
                                Tuple.Create("Lock keyboard", kb, (Control)hKb),
                                Tuple.Create("Lock mouse and touchpad", ms, (Control)hMs) };
            foreach (var n in named)
            {
                if (n.Item2.IsEmpty) continue;
                if (!n.Item2.HasStrongModifier)
                {
                    Fail("\u201C" + n.Item1 + "\u201D needs Ctrl, Alt or Win plus another key, so it isn't pressed by accident.", n.Item3);
                    return;
                }
                if (n.Item2.SameAs(un))
                {
                    Fail("\u201C" + n.Item1 + "\u201D can't be the same as the unlock combo.", n.Item3);
                    return;
                }
            }
            for (int i = 0; i < named.Length; i++)
                for (int j = i + 1; j < named.Length; j++)
                    if (!named[i].Item2.IsEmpty && named[i].Item2.SameAs(named[j].Item2))
                    {
                        Fail("\u201C" + named[i].Item1 + "\u201D and \u201C" + named[j].Item1 + "\u201D use the same keys.", named[j].Item3);
                        return;
                    }
            foreach (var n in named)
            {
                if (n.Item2.IsEmpty || canRegister == null) continue;
                if (!canRegister(n.Item2))
                {
                    Fail(n.Item2 + " is already used by Windows or another app. Pick different keys for \u201C" + n.Item1 + "\u201D.", n.Item3);
                    return;
                }
            }

            string p = pw1.Box.Text;
            if (p.Length > 0 || !s.HasPassword)
            {
                if (p.Length < 4) { pw1.State = FieldState.Bad; Fail("Choose a password with at least 4 characters.", pw1.Box); return; }
                if (p != pw2.Box.Text) { pw2.State = FieldState.Bad; Fail("The two passwords don't match.", pw2.Box); return; }
            }

            s.LockBoth = both;
            s.LockKeyboard = kb;
            s.LockMouse = ms;
            s.Unlock = un;
            if (p.Length > 0) s.SetPassword(p);
            s.ShowBadge = tBadge.Checked;
            s.DisableTouchpad = tTouch.Checked;
            s.TestBeforeBoth = tTest.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>Warning shown before a full lock. You must prove you remember the combo or the password.</summary>
    class LockTestForm : FluentForm
    {
        readonly Settings s;
        readonly FieldBox pw;
        readonly HotkeyChip combo;
        readonly TextBlock result;
        readonly FluentButton bLock;
        readonly CheckBox cSkip;
        bool verified;

        public bool OpenSettingsRequested { get; private set; }
        public bool SkipForSession { get { return cSkip.Checked; } }

        public LockTestForm(Settings settings, Icon icon)
            : base(Theme.S(480), new Padding(Theme.S(24), Theme.S(20), Theme.S(24), Theme.S(20)))
        {
            s = settings;
            Text = "Lock keyboard and mouse";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;

            Root.Controls.Add(new IconHeader(Theme.GWarning, Theme.Bad, Theme.BadBg, "Everything will stop responding",
                "Your keyboard, mouse and touchpad will be locked. Unlock with your secret combo, or type your password and " +
                "press Enter. Nothing appears on screen while you type. Ctrl+Alt+Del always works as an emergency exit."));

            Root.Controls.Add(new TextBlock("Prove you remember: type your password", Theme.SmallStrong, Theme.Text) { Margin = new Padding(0, Theme.S(22), 0, Theme.S(6)) });
            var pwRow = new Row(RowAlign.FillFirst);
            pw = new FieldBox(true) { Height = Theme.S(34) };
            pw.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter && !verified) { e.SuppressKeyPress = true; CheckPassword(); } };
            var bCheck = new FluentButton("Check", ButtonKind.Secondary, null) { Height = Theme.S(34) };
            bCheck.Width = Math.Max(bCheck.Width, Theme.S(84));
            bCheck.Click += delegate { CheckPassword(); };
            pwRow.Controls.Add(pw);
            pwRow.Controls.Add(bCheck);
            Root.Controls.Add(pwRow);

            Root.Controls.Add(new TextBlock("or press your unlock combo", Theme.SmallStrong, Theme.Text) { Margin = new Padding(0, Theme.S(14), 0, Theme.S(6)) });
            combo = new HotkeyChip { AllowClear = false, Placeholder = "Click here, then press your combo", Height = Theme.S(34) };
            combo.ValueChanged += delegate { CheckCombo(); };
            Root.Controls.Add(combo);

            result = new TextBlock(" ", Theme.SmallStrong, Theme.Sub) { Margin = new Padding(0, Theme.S(10), 0, 0) };
            Root.Controls.Add(result);

            var forgot = new LinkText("Forgot? Open settings to see your combo or set a new password") { Margin = new Padding(0, Theme.S(4), 0, 0) };
            forgot.Click += delegate { OpenSettingsRequested = true; DialogResult = DialogResult.Cancel; Close(); };
            Root.Controls.Add(forgot);

            cSkip = new CheckBox { Text = "Don't ask again until InputLock restarts", Font = Theme.Small, ForeColor = Theme.Sub, Height = Theme.S(24), Margin = new Padding(0, Theme.S(12), 0, 0) };
            Root.Controls.Add(cSkip);

            var buttons = new Row(RowAlign.FillFirst) { Margin = new Padding(0, Theme.S(18), 0, 0) };
            bLock = new FluentButton("Lock both now", ButtonKind.Primary, Theme.GLock) { Height = Theme.S(38), Enabled = false };
            bLock.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            var cancel = new FluentButton("Cancel", ButtonKind.Secondary, null) { Height = Theme.S(38), DialogResult = DialogResult.Cancel };
            cancel.Width = Math.Max(cancel.Width, Theme.S(100));
            buttons.Controls.Add(bLock);
            buttons.Controls.Add(cancel);
            Root.Controls.Add(buttons);

            CancelButton = cancel;
            Shown += delegate { Activate(); pw.Box.Focus(); };
            FinishLayout();
        }

        void CheckPassword()
        {
            if (verified) return;
            if (pw.Box.Text.Length == 0) { Say("Type your password first.", Theme.Bad); pw.Box.Focus(); return; }
            Cursor = Cursors.WaitCursor;
            bool ok = s.VerifyPassword(pw.Box.Text);
            Cursor = Cursors.Default;
            if (ok) { pw.State = FieldState.Good; Verified(); }
            else
            {
                pw.State = FieldState.Bad;
                Say("That's not your password. Try again.", Theme.Bad);
                pw.Box.SelectAll();
                pw.Box.Focus();
            }
        }

        void CheckCombo()
        {
            if (verified) return;
            if (combo.Value.SameAs(s.Unlock)) Verified();
            else Say("That's not your unlock combo. Try again.", Theme.Bad);
        }

        void Say(string text, Color c)
        {
            result.ForeColor = c;
            result.Text = text;
        }

        void Verified()
        {
            verified = true;
            Say("\u2713  Verified. You're ready to lock.", Theme.Good);
            bLock.Enabled = true;
            AcceptButton = bLock;
            bLock.Focus();
        }
    }
}
