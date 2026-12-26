using System;
using System.Drawing;
using System.Windows.Forms;

namespace InputLock
{
    enum NavPage { Lock, Shortcuts, Security, Options }

    /// <summary>The one InputLock window: a sidebar on the left and the current page on the right.</summary>
    class MainForm : FluentForm
    {
        readonly App app;
        readonly NavBar nav;
        readonly ScrollHost host;
        readonly ToolTip tips = new ToolTip { InitialDelay = 400, ReshowDelay = 200, AutoPopDelay = 8000 };
        Page page;

        public MainForm(App a)
        {
            app = a;
            Text = "InputLock";
            Icon = a.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            // Every page fits this size. On a very small screen the window shrinks and the page scrolls instead.
            int titleBar = SystemInformation.CaptionHeight + SystemInformation.FixedFrameBorderSize.Height * 2 + Theme.S(12);
            ClientSize = new Size(Theme.S(640), Math.Min(Theme.S(460), Screen.PrimaryScreen.WorkingArea.Height - titleBar));

            int navWidth = Theme.S(160);
            nav = new NavBar { Bounds = new Rectangle(0, 0, navWidth, ClientSize.Height) };
            nav.Items.Add(new NavBar.Item { Glyph = Theme.GLock, Text = "Lock" });
            nav.Items.Add(new NavBar.Item { Glyph = Theme.GKeyboard, Text = "Shortcuts" });
            nav.Items.Add(new NavBar.Item { Glyph = Theme.GShield, Text = "Security" });
            nav.Items.Add(new NavBar.Item { Glyph = Theme.GSettings, Text = "Options" });
            nav.Picked += i => Open((NavPage)i, true);

            var bHide = new FluentButton("Hide", ButtonKind.Ghost, Theme.GHide);
            bHide.Location = new Point(Theme.S(12), ClientSize.Height - bHide.Height - Theme.S(12));
            bHide.Click += delegate { HideToTray(); };
            tips.SetToolTip(bHide, "Hide to the system tray");
            nav.Controls.Add(bHide);

            host = new ScrollHost { Bounds = new Rectangle(navWidth, 0, ClientSize.Width - navWidth, ClientSize.Height), BackColor = Theme.Window };
            Controls.Add(nav);
            Controls.Add(host);
            Open(NavPage.Lock, false);
        }

        public Page Current { get { return page; } }

        /// <summary>True while a page is open that must be finished or cancelled first (setup, check before a full lock).</summary>
        public bool Busy { get { return Visible && page != null && page.Modal; } }

        public void Open(NavPage p, bool fromNav)
        {
            switch (p)
            {
                case NavPage.Shortcuts: Go(new ShortcutsPage(app), fromNav); break;
                case NavPage.Security: Go(new SecurityPage(app, null), fromNav); break;
                case NavPage.Options: Go(new OptionsPage(app), fromNav); break;
                default: Go(new LockPage(app), fromNav); break;
            }
        }

        public void GoHome()
        {
            if (page is LockPage) RefreshState();
            else Open(NavPage.Lock, false);
        }

        public void Go(Page next) { Go(next, false); }

        void Go(Page next, bool keepFocusOnNav)
        {
            var old = page;
            page = next;
            host.SuspendLayout();
            if (old != null) host.Controls.Remove(old);
            host.AutoScrollPosition = Point.Empty;
            next.Location = Point.Empty;
            host.Controls.Add(next);
            host.ResumeLayout(true);
            AcceptButton = next.Accept;
            CancelButton = next.Dismiss;
            if (old != null)
            {
                // The old page may still be running the click that brought us here, so dispose it afterwards.
                if (IsHandleCreated) BeginInvoke((Action)old.Dispose); else old.Dispose();
            }
            app.PauseHotkeys(false);
            RefreshState();
            ActiveControl = keepFocusOnNav || next.FirstFocus == null ? nav : next.FirstFocus;
        }

        public void RefreshState()
        {
            // While something is locked only the Lock page is available, so nobody can change settings with a free mouse.
            bool free = app.Current == Scope.None && !page.Modal;
            nav.Items[(int)NavPage.Lock].Enabled = !page.Modal;
            for (int i = 1; i < nav.Items.Count; i++) nav.Items[i].Enabled = free;
            nav.Selected = page.Modal ? -1 : (int)page.Nav;
            page.RefreshState();
        }

        /// <summary>Hides the window. The next time it opens, it starts on the Lock page.</summary>
        public void HideToTray()
        {
            if (page.Modal) page.Cancel();
            Hide();
            GoHome();
            app.NotifyStillRunning();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !app.Exiting)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
