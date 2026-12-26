using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InputLock
{
    /// <summary>DPI helpers.</summary>
    static class Ui
    {
        static float scale = -1;

        public static float Scale
        {
            get
            {
                if (scale < 0)
                    using (var f = new Form()) using (var g = f.CreateGraphics()) scale = g.DpiX / 96f;
                return scale;
            }
        }

        public static int S(float v) { return (int)Math.Round(v * Scale); }
    }

    /// <summary>"Fluent light" palette, fonts and drawing helpers (Windows 11 look).</summary>
    static class Theme
    {
        public static readonly Color Window = C(0xF3F3F3), Card = Color.White, Border = C(0xE3E3E3),
            Text = C(0x1B1B1B), Sub = C(0x5F5F5F), Disabled = C(0xA3A3A3),
            Accent = C(0x0067C0), AccentHover = C(0x1975C5), AccentDown = C(0x3183CA),
            Good = C(0x0F7B0F), GoodHover = C(0x2B8A2B), GoodDown = C(0x469946), GoodBg = C(0xDFF6DD),
            Bad = C(0xB3261E), BadBg = C(0xFDE7E9),
            Key = C(0xF6F6F6), KeyBorder = C(0xD3D3D3), FieldBorder = C(0xC9C9C9),
            RowHover = C(0xF6F6F6), RowDown = C(0xEFEFEF), Secondary = C(0xFBFBFB), SecondaryHover = C(0xF4F4F4);

        public static readonly Font Body = new Font("Segoe UI", 10f);
        public static readonly Font Small = new Font("Segoe UI", 9f);
        public static readonly Font Strong = new Font("Segoe UI Semibold", 10f);
        public static readonly Font SmallStrong = new Font("Segoe UI Semibold", 9f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 12.5f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 15f);
        public static readonly Font KeyFont = new Font("Segoe UI", 8.5f);

        // Segoe Fluent Icons / Segoe MDL2 Assets code points
        public const string GLock = "\uE72E", GUnlock = "\uE785", GKeyboard = "\uE765", GMouse = "\uE962",
            GSettings = "\uE713", GPin = "\uE718", GHide = "\uE921", GWarning = "\uE7BA", GCheck = "\uE73E",
            GKey = "\uE8D7", GView = "\uE890", GShield = "\uEA18", GBoth = "\uE72E",
            GTimer = "\uE916", GPower = "\uE7E8", GChevron = "\uE70D";

        static readonly string iconFamily = PickIconFont();
        static readonly Dictionary<float, Font> iconFonts = new Dictionary<float, Font>();

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        static string PickIconFont()
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (var f in fonts.Families) if (f.Name == "Segoe Fluent Icons") return f.Name;
                foreach (var f in fonts.Families) if (f.Name == "Segoe MDL2 Assets") return f.Name;
            }
            return null;
        }

        public static bool HasIcons { get { return iconFamily != null; } }

        public static Font Icon(float size)
        {
            Font f;
            if (!iconFonts.TryGetValue(size, out f))
            {
                f = new Font(iconFamily ?? "Segoe UI Symbol", size);
                iconFonts[size] = f;
            }
            return f;
        }

        public static int S(float v) { return Ui.S(v); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            float d = Math.Max(1f, rad * 2);
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Anti-aliased rounded rectangle; the border is drawn inside the rectangle.</summary>
        public static void FillRound(Graphics g, Rectangle r, int rad, Color fill, Color border, float borderWidth)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float inset = borderWidth > 0 ? borderWidth / 2f : 0f;
            var rf = new RectangleF(r.X + inset, r.Y + inset, r.Width - 1 - inset * 2 + (borderWidth > 0 ? 0 : 1), r.Height - 1 - inset * 2 + (borderWidth > 0 ? 0 : 1));
            using (var p = Round(rf, rad))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (borderWidth > 0) using (var pen = new Pen(border, borderWidth)) g.DrawPath(pen, p);
            }
            g.SmoothingMode = old;
        }

        public static void Draw(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        public static Size Measure(string s, Font f)
        {
            return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        public static void Glyph(Graphics g, string glyph, float size, Rectangle r, Color c)
        {
            Draw(g, glyph, Icon(size), r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        static string[] KeyParts(Hotkey h)
        {
            return h.ToString().Split(new[] { " + " }, StringSplitOptions.None);
        }

        public static int KeysWidth(Hotkey h)
        {
            if (h.IsEmpty) return 0;
            int w = 0;
            foreach (var p in KeyParts(h)) w += Measure(p, KeyFont).Width + S(12) + S(4);
            return w - S(4);
        }

        /// <summary>Draws a hotkey as small keycaps starting at x, vertically centred on cy. Returns the end x.</summary>
        public static int DrawKeys(Graphics g, Hotkey h, int x, int cy, bool faded)
        {
            if (h.IsEmpty) return x;
            int kh = S(21);
            foreach (var p in KeyParts(h))
            {
                int w = Measure(p, KeyFont).Width + S(12);
                var r = new Rectangle(x, cy - kh / 2, w, kh);
                FillRound(g, r, S(4), Key, KeyBorder, 1f);
                using (var pen = new Pen(KeyBorder, 1f))
                    g.DrawLine(pen, r.Left + S(3), r.Bottom - 1, r.Right - S(3) - 1, r.Bottom - 1);
                Draw(g, p, KeyFont, new Rectangle(r.X, r.Y - 1, r.Width, r.Height), faded ? Disabled : Sub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                x += w + S(4);
            }
            return x - S(4);
        }
    }

    interface IAutoHeight { int HeightFor(int width); }

    /// <summary>Base for the InputLock window: Fluent colours, title bar tinted to match (Windows 11).</summary>
    class FluentForm : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public FluentForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Body;
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterScreen;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int c = ColorTranslator.ToWin32(Theme.Window);
                DwmSetWindowAttribute(Handle, 35 /* DWMWA_CAPTION_COLOR */, ref c, 4);
            }
            catch { }
        }
    }

    /// <summary>Lays children out top to bottom and sizes itself to fit. Optionally draws a rounded card.</summary>
    class Stack : Panel, IAutoHeight
    {
        public bool IsCard;
        bool busy;

        public Stack()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public static Stack Card()
        {
            return new Stack { IsCard = true, BackColor = Theme.Card, Padding = new Padding(Theme.S(14), Theme.S(2), Theme.S(14), Theme.S(2)) };
        }

        public int HeightFor(int width)
        {
            if (Width != width) Width = width;
            PerformLayout();
            return Height;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (busy) return;
            busy = true;
            try
            {
                int y = Padding.Top;
                int w = ClientSize.Width - Padding.Horizontal;
                foreach (Control c in Controls)
                {
                    if (!c.Visible) continue;
                    y += c.Margin.Top;
                    int cw = w - c.Margin.Horizontal;
                    var auto = c as IAutoHeight;
                    int h = auto != null ? auto.HeightFor(cw) : c.Height;
                    c.SetBounds(Padding.Left + c.Margin.Left, y, cw, h);
                    y += h + c.Margin.Bottom;
                }
                int newH = y + Padding.Bottom;
                if (Height != newH) Height = newH;
            }
            finally { busy = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!IsCard) { e.Graphics.Clear(BackColor); return; }
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            Theme.FillRound(e.Graphics, ClientRectangle, Theme.S(8), Theme.Card, Theme.Border, 1f);
        }
    }

    enum RowAlign { Right, FillFirst }

    /// <summary>Lays children out left to right.</summary>
    class Row : Panel, IAutoHeight
    {
        static readonly int Gap = Theme.S(8);
        readonly RowAlign align;

        public Row(RowAlign align)
        {
            this.align = align;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public int HeightFor(int width)
        {
            int h = 0;
            foreach (Control c in Controls) if (c.Visible) h = Math.Max(h, c.Height);
            return h;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            var list = new List<Control>();
            foreach (Control c in Controls) if (c.Visible) list.Add(c);
            if (list.Count == 0) return;
            int total = Gap * (list.Count - 1);
            foreach (var c in list) total += c.Width;
            if (align == RowAlign.FillFirst)
            {
                int others = total - list[0].Width;
                list[0].Width = Math.Max(10, ClientSize.Width - others);
                total = list[0].Width + others;
            }
            int x = ClientSize.Width - total;
            foreach (var c in list)
            {
                c.Location = new Point(x, (ClientSize.Height - c.Height) / 2);
                x += c.Width + Gap;
            }
        }

        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(BackColor); }
    }

    /// <summary>Wrapping text.</summary>
    class TextBlock : Control, IAutoHeight
    {
        public bool Center;

        public TextBlock(string text, Font font, Color color)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = text;
            Font = font;
            ForeColor = color;
            TabStop = false;
        }

        TextFormatFlags Flags
        {
            get { return TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (Center ? TextFormatFlags.HorizontalCenter : 0); }
        }

        public int HeightFor(int width)
        {
            string t = string.IsNullOrEmpty(Text) ? " " : Text;
            return TextRenderer.MeasureText(t, Font, new Size(Math.Max(1, width), int.MaxValue), Flags).Height;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (Parent != null) Parent.PerformLayout();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Disabled, Flags);
        }
    }

    /// <summary>Clickable accent-coloured text.</summary>
    class LinkText : TextBlock
    {
        bool hover;

        public LinkText(string text) : base(text, Theme.Small, Theme.Accent)
        {
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            using (var f = new Font(Font, hover ? FontStyle.Underline : FontStyle.Regular))
                TextRenderer.DrawText(e.Graphics, Text, f, ClientRectangle, hover ? Theme.AccentHover : Theme.Accent,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    enum ButtonKind { Primary, Success, Secondary, Ghost }

    /// <summary>Rounded Fluent button. Still a real Button, so the keyboard and AcceptButton work.</summary>
    class FluentButton : Button
    {
        public ButtonKind Kind;
        public string Glyph;
        bool hover, down;

        public FluentButton(string text, ButtonKind kind, string glyph)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = text;
            Kind = kind;
            Glyph = glyph;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Font = kind == ButtonKind.Primary || kind == ButtonKind.Success ? Theme.Strong : Theme.Body;
            Cursor = Cursors.Hand;
            Height = Theme.S(34);
            FitWidth();
        }

        public void FitWidth()
        {
            int w = Theme.Measure(Text, Font).Width + Theme.S(Kind == ButtonKind.Ghost ? 16 : 32);
            if (!string.IsNullOrEmpty(Glyph)) w += Theme.S(22);
            Width = w;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            Color fill, border = Color.Empty, text;
            float bw = 0;
            switch (Kind)
            {
                case ButtonKind.Primary:
                    fill = !Enabled ? Color.FromArgb(0xE3, 0xE3, 0xE3) : down ? Theme.AccentDown : hover ? Theme.AccentHover : Theme.Accent;
                    text = Enabled ? Color.White : Theme.Disabled;
                    break;
                case ButtonKind.Success:
                    fill = down ? Theme.GoodDown : hover ? Theme.GoodHover : Theme.Good;
                    text = Color.White;
                    break;
                case ButtonKind.Secondary:
                    fill = down ? Theme.RowDown : hover ? Theme.SecondaryHover : Theme.Secondary;
                    border = Theme.Border; bw = 1f;
                    text = Enabled ? Theme.Text : Theme.Disabled;
                    break;
                default:
                    fill = down ? Color.FromArgb(18, 0, 0, 0) : hover ? Color.FromArgb(10, 0, 0, 0) : Color.Transparent;
                    text = Enabled ? Theme.Text : Theme.Disabled;
                    break;
            }
            if (fill.A > 0 || bw > 0) Theme.FillRound(g, ClientRectangle, Theme.S(5), fill, border, bw);

            int tw = Theme.Measure(Text, Font).Width;
            bool hasGlyph = !string.IsNullOrEmpty(Glyph);
            int cw = tw + (hasGlyph ? Theme.S(22) : 0);
            int x = Kind == ButtonKind.Ghost ? Theme.S(8) : (Width - cw) / 2;
            if (hasGlyph)
            {
                Theme.Glyph(g, Glyph, 10.5f, new Rectangle(x, 0, Theme.S(16), Height),
                    Kind == ButtonKind.Ghost || Kind == ButtonKind.Secondary ? (Enabled ? Theme.Sub : Theme.Disabled) : text);
                x += Theme.S(22);
            }
            Theme.Draw(g, Text, Font, new Rectangle(x, 0, tw + 2, Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            if (Focused && ShowFocusCues)
                Theme.FillRound(g, ClientRectangle, Theme.S(5), Color.Transparent, Theme.Text, 2f);
        }
    }

    /// <summary>Windows 11 style on/off switch (a real CheckBox underneath).</summary>
    class ToggleSwitch : CheckBox
    {
        bool hover;

        public ToggleSwitch(bool on)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Checked = on;
            AutoSize = false;
            Size = new Size(Theme.S(40), Theme.S(20));
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            var r = new Rectangle(0, 0, Width, Height);
            int rad = Height / 2;
            if (Checked) Theme.FillRound(g, r, rad, hover ? Theme.AccentHover : Theme.Accent, Color.Empty, 0);
            else Theme.FillRound(g, r, rad, hover ? Color.FromArgb(0xF3, 0xF3, 0xF3) : Color.White, Color.FromArgb(0x86, 0x86, 0x86), 1f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Checked ? Theme.S(12) : Theme.S(11);
            int cx = Checked ? Width - Height / 2 - 1 : Height / 2;
            using (var b = new SolidBrush(Checked ? Color.White : Color.FromArgb(0x5D, 0x5D, 0x5D)))
                g.FillEllipse(b, cx - d / 2f, Height / 2f - d / 2f - 0.5f, d, d);
            if (Focused && ShowFocusCues) Theme.FillRound(g, r, rad, Color.Transparent, Theme.Text, 1.5f);
        }
    }

    /// <summary>
    /// Field that records a key combination and shows it as keycaps. Recording starts with a click (or Space) and ends
    /// once every key is released, so a new shortcut can't fire while it is still being held down.
    /// </summary>
    class HotkeyChip : Control
    {
        Hotkey value;
        uint partial, settleVk;
        bool capturing, settling, starting, hover;
        public bool AllowClear = true;
        /// <summary>Keep recording after each combination (used where a wrong one can simply be tried again).</summary>
        public bool KeepCapturing;
        public string Placeholder = "None";
        public event EventHandler ValueChanged;
        /// <summary>True when recording starts, false when it ends.</summary>
        public event Action<bool> CaptureChanged;

        public HotkeyChip()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Size = new Size(Theme.S(168), Theme.S(32));
            Cursor = Cursors.Hand;
        }

        public Hotkey Value
        {
            get { return value; }
            set { this.value = value; Invalidate(); }
        }

        void SetCapturing(bool on)
        {
            partial = 0;
            settling = starting = false;
            Invalidate();
            if (capturing == on) return;
            capturing = on;
            var h = CaptureChanged;
            if (h != null) h(on);
        }

        /// <summary>Ignore further keys until this one and all modifiers are up.</summary>
        void Settle(uint vk) { settling = true; settleVk = vk; }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); SetCapturing(true); base.OnMouseDown(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { SetCapturing(false); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            if (!capturing) return base.IsInputKey(keyData);
            Keys k = keyData & Keys.KeyCode;
            bool plain = (keyData & Keys.Modifiers) == Keys.None;
            return !(plain && (k == Keys.Tab || k == Keys.Enter));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!capturing)
            {
                if (keyData != Keys.Space) return base.ProcessCmdKey(ref msg, keyData);
                SetCapturing(true);
                starting = true;
                Settle((uint)Keys.Space);
                return true;
            }
            if (keyData == Keys.Escape) { SetCapturing(false); return true; }
            if (keyData == Keys.Tab || keyData == Keys.Enter) return base.ProcessCmdKey(ref msg, keyData);
            return false; // let combinations reach OnKeyDown instead of form shortcuts
        }

        static bool IsDown(uint vk) { return (Native.GetKeyState((int)vk) & 0x8000) != 0; }
        static bool WinDown() { return IsDown(0x5B) || IsDown(0x5C); }

        static bool IsModifierKey(Keys k)
        {
            return k == Keys.ControlKey || k == Keys.Menu || k == Keys.ShiftKey || k == Keys.LWin || k == Keys.RWin ||
                   k == Keys.LControlKey || k == Keys.RControlKey || k == Keys.LShiftKey || k == Keys.RShiftKey || k == Keys.LMenu || k == Keys.RMenu;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!capturing) { base.OnKeyDown(e); return; }
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (settling) return;
            Keys k = e.KeyCode;
            if ((k == Keys.Back || k == Keys.Delete) && e.Modifiers == Keys.None)
            {
                if (AllowClear) Record(Hotkey.None, (uint)k);
                return;
            }
            uint mods = 0;
            if (e.Control) mods |= Native.MOD_CONTROL;
            if (e.Alt) mods |= Native.MOD_ALT;
            if (e.Shift) mods |= Native.MOD_SHIFT;
            if (WinDown()) mods |= Native.MOD_WIN;
            if (IsModifierKey(k)) { partial = mods; Invalidate(); return; }
            Record(new Hotkey(mods, (uint)k), (uint)k);
        }

        void Record(Hotkey h, uint vk)
        {
            value = h;
            partial = 0;
            Settle(vk);
            Invalidate();
            var changed = ValueChanged;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (!capturing) { base.OnKeyUp(e); return; }
            e.Handled = true;
            if (e.Control || e.Alt || e.Shift || WinDown()) return;
            partial = 0;
            Invalidate();
            if (!settling || IsDown(settleVk)) return;
            if (starting || KeepCapturing) settling = starting = false;
            else SetCapturing(false);
        }

#if TESTBUILD
        /// <summary>Records a combination as if it had been clicked, pressed and released.</summary>
        public void TestPress(Hotkey h)
        {
            Focus();
            SetCapturing(true);
            Keys k = (Keys)h.Vk;
            if ((h.Mods & Native.MOD_CONTROL) != 0) k |= Keys.Control;
            if ((h.Mods & Native.MOD_ALT) != 0) k |= Keys.Alt;
            if ((h.Mods & Native.MOD_SHIFT) != 0) k |= Keys.Shift;
            OnKeyDown(new KeyEventArgs(k));
            OnKeyUp(new KeyEventArgs((Keys)h.Vk));
        }

        public bool Capturing { get { return capturing; } }
#endif

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            var r = ClientRectangle;
            Theme.FillRound(g, r, Theme.S(5), hover && !capturing ? Color.FromArgb(0xFA, 0xFA, 0xFA) : Color.White,
                capturing ? Theme.Accent : Theme.FieldBorder, capturing ? 2f : 1f);
            int cy = Height / 2;
            int x = Theme.S(8);
            if (capturing && !settling && partial != 0)
            {
                string mods = new Hotkey(partial, 1).ToString();
                mods = mods.Substring(0, mods.LastIndexOf('+')).Trim();
                int end = DrawPartial(g, mods, x, cy);
                Theme.Draw(g, "\u2026", Theme.Body, new Rectangle(end + Theme.S(4), 0, Theme.S(20), Height), Theme.Sub, TextFormatFlags.VerticalCenter);
            }
            else if (capturing && (!settling || starting))
            {
                Theme.Draw(g, "Press the keys\u2026", Theme.Small, new Rectangle(x, 0, Width - x, Height), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else if (value.IsEmpty)
            {
                Theme.Draw(g, Placeholder, Theme.Small, new Rectangle(x, 0, Width - x, Height), Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            else Theme.DrawKeys(g, value, x, cy, false);
            if (Focused && !capturing && ShowFocusCues) Theme.FillRound(g, r, Theme.S(5), Color.Transparent, Theme.Text, 2f);
        }

        static int DrawPartial(Graphics g, string mods, int x, int cy)
        {
            int end = x;
            int kh = Theme.S(21);
            foreach (var p in mods.Split('+'))
            {
                string t = p.Trim();
                int w = Theme.Measure(t, Theme.KeyFont).Width + Theme.S(12);
                var r = new Rectangle(end, cy - kh / 2, w, kh);
                Theme.FillRound(g, r, Theme.S(4), Theme.Key, Theme.KeyBorder, 1f);
                Theme.Draw(g, t, Theme.KeyFont, new Rectangle(r.X, r.Y - 1, r.Width, r.Height), Theme.Sub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                end += w + Theme.S(4);
            }
            return end - Theme.S(4);
        }
    }

    enum FieldState { Normal, Good, Bad }

    /// <summary>Rounded text field.</summary>
    class FieldBox : Panel
    {
        public readonly TextBox Box;
        FieldState state;

        public FieldBox(bool password)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Box = new TextBox { BorderStyle = BorderStyle.None, Font = Theme.Body, BackColor = Color.White, ForeColor = Theme.Text, UseSystemPasswordChar = password };
            Controls.Add(Box);
            Size = new Size(Theme.S(200), Theme.S(32));
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Box.TextChanged += delegate { if (state == FieldState.Bad) State = FieldState.Normal; };
            Click += delegate { Box.Focus(); };
            Cursor = Cursors.IBeam;
        }

        public FieldState State
        {
            get { return state; }
            set { state = value; PerformLayout(); Invalidate(); }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int right = state == FieldState.Good ? Theme.S(30) : Theme.S(10);
            Box.SetBounds(Theme.S(10), (Height - Box.Height) / 2, Math.Max(10, Width - Theme.S(10) - right), Box.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Color border = state == FieldState.Good ? Theme.Good : state == FieldState.Bad ? Theme.Bad : Box.Focused ? Theme.Accent : Theme.FieldBorder;
            float bw = state != FieldState.Normal || Box.Focused ? 2f : 1f;
            Theme.FillRound(g, ClientRectangle, Theme.S(5), Color.White, border, bw);
            if (state == FieldState.Good)
                Theme.Glyph(g, Theme.GCheck, 10f, new Rectangle(Width - Theme.S(28), 0, Theme.S(20), Height), Theme.Good);
        }
    }

    /// <summary>One row inside a settings card: icon, label, and a control on the right.</summary>
    class SettingRow : Panel
    {
        readonly string glyph;
        readonly Control right;
        readonly bool separator;

        public SettingRow(string glyph, string label, Control right, bool separator)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.glyph = glyph;
            this.right = right;
            this.separator = separator;
            Text = label;
            BackColor = Theme.Card;
            Height = Theme.S(48);
            Controls.Add(right);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            right.Location = new Point(Width - right.Width, (Height - right.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (separator) using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, 0, Width, 0);
            Theme.Glyph(g, glyph, 11.5f, new Rectangle(0, 0, Theme.S(22), Height), Theme.Sub);
            Theme.Draw(g, Text, Theme.Body, new Rectangle(Theme.S(34), 0, Width - Theme.S(34) - right.Width - Theme.S(8), Height),
                Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Main window header: app tile, name and status pill.</summary>
    class AppHeader : Control, IAutoHeight
    {
        public bool Locked;
        public string Status = "Unlocked";

        public AppHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public int HeightFor(int width) { return Theme.S(48); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            int t = Theme.S(46);
            var tile = new Rectangle(0, (Height - t) / 2, t, t);
            Theme.FillRound(g, tile, Theme.S(9), Theme.Accent, Color.Empty, 0);
            Theme.Glyph(g, Locked ? Theme.GLock : Theme.GUnlock, 17f, tile, Color.White);

            int x = t + Theme.S(14);
            Theme.Draw(g, "InputLock", Theme.Title, new Rectangle(x, Theme.S(-2), Width - x, Theme.S(28)), Theme.Text, TextFormatFlags.SingleLine);

            string pill = "\u25CF  " + Status;
            Size ps = Theme.Measure(pill, Theme.SmallStrong);
            var pr = new Rectangle(x, Theme.S(27), ps.Width + Theme.S(18), Theme.S(21));
            Theme.FillRound(g, pr, pr.Height / 2, Locked ? Theme.BadBg : Theme.GoodBg, Color.Empty, 0);
            Theme.Draw(g, pill, Theme.SmallStrong, pr, Locked ? Theme.Bad : Theme.Good,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Card with clickable lock options (owner-drawn list).</summary>
    class OptionList : Control, IAutoHeight
    {
        public class Item
        {
            public string Glyph, Text;
            public Hotkey Keys;
            public bool Enabled = true;
            public Action Click;
        }

        public readonly List<Item> Items = new List<Item>();
        int hoverIx = -1, downIx = -1, focusIx = -1;

        public OptionList()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }

        int RowH { get { return Theme.S(50); } }

        public int HeightFor(int width) { return Items.Count * RowH + 2; }

        int IndexAt(Point p)
        {
            int i = (p.Y - 1) / RowH;
            return p.Y >= 1 && i >= 0 && i < Items.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hoverIx) { hoverIx = i; Invalidate(); }
            Cursor = i >= 0 && Items[i].Enabled ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hoverIx = -1; downIx = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { downIx = IndexAt(e.Location); Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            bool fire = e.Button == MouseButtons.Left && i >= 0 && i == downIx && Items[i].Enabled;
            downIx = -1;
            Invalidate();
            base.OnMouseUp(e);
            if (fire && Items[i].Click != null) Items[i].Click();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (focusIx < 0 || !Items[focusIx].Enabled) focusIx = Items.FindIndex(x => x.Enabled);
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            return c == Keys.Up || c == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int step = e.KeyCode == Keys.Down ? 1 : -1;
                for (int i = focusIx + step; i >= 0 && i < Items.Count; i += step)
                    if (Items[i].Enabled) { focusIx = i; break; }
                Invalidate();
                e.Handled = true;
            }
            else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && focusIx >= 0 && Items[focusIx].Enabled)
            {
                e.Handled = true;
                if (Items[focusIx].Click != null) Items[focusIx].Click();
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            var card = new Rectangle(0, 0, Width, Height);
            Theme.FillRound(g, card, Theme.S(8), Theme.Card, Theme.Border, 1f);

            using (var clip = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Theme.S(7)))
            {
                var oldClip = g.Clip;
                g.SetClip(clip);
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i];
                    var r = new Rectangle(1, 1 + i * RowH, Width - 2, RowH);
                    if (it.Enabled && (i == downIx || i == hoverIx))
                        using (var b = new SolidBrush(i == downIx ? Theme.RowDown : Theme.RowHover)) g.FillRectangle(b, r);
                    if (i > 0) using (var p = new Pen(Theme.Border)) g.DrawLine(p, r.Left + Theme.S(52), r.Top, r.Right - Theme.S(14), r.Top);

                    Color fg = it.Enabled ? Theme.Text : Theme.Disabled;
                    Theme.Glyph(g, it.Glyph, 13f, new Rectangle(r.Left + Theme.S(14), r.Top, Theme.S(26), r.Height), it.Enabled ? Theme.Accent : Theme.Disabled);
                    int kw = Theme.KeysWidth(it.Keys);
                    Theme.Draw(g, it.Text, Theme.Body, new Rectangle(r.Left + Theme.S(52), r.Top, r.Width - Theme.S(52) - kw - Theme.S(24), r.Height), fg,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    Theme.DrawKeys(g, it.Keys, r.Right - Theme.S(14) - kw, r.Top + r.Height / 2, !it.Enabled);

                    if (Focused && ShowFocusCues && i == focusIx && it.Enabled)
                        Theme.FillRound(g, Rectangle.Inflate(r, -Theme.S(3), -Theme.S(3)), Theme.S(5), Color.Transparent, Theme.Text, 2f);
                }
                g.Clip = oldClip;
            }
        }
    }

    /// <summary>Icon in a tinted circle with a title and wrapping body text.</summary>
    class IconHeader : Control, IAutoHeight
    {
        readonly string glyph, title, body;
        readonly Color tint, fg;

        public IconHeader(string glyph, Color fg, Color tint, string title, string body)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.glyph = glyph; this.fg = fg; this.tint = tint; this.title = title; this.body = body;
        }

        int TextX { get { return Theme.S(52); } }
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        public int HeightFor(int width)
        {
            int tw = Math.Max(1, width - TextX);
            int th = TextRenderer.MeasureText(title, Theme.Heading, new Size(tw, int.MaxValue), Wrap).Height;
            int bh = TextRenderer.MeasureText(body, Theme.Body, new Size(tw, int.MaxValue), Wrap).Height;
            return Math.Max(Theme.S(40), th + Theme.S(4) + bh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Window);
            int d = Theme.S(40);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(tint)) g.FillEllipse(b, 0, 0, d - 1, d - 1);
            Theme.Glyph(g, glyph, 14f, new Rectangle(0, 0, d, d), fg);
            int tw = Width - TextX;
            int th = TextRenderer.MeasureText(title, Theme.Heading, new Size(tw, int.MaxValue), Wrap).Height;
            TextRenderer.DrawText(g, title, Theme.Heading, new Rectangle(TextX, 0, tw, th), Theme.Text, Wrap);
            TextRenderer.DrawText(g, body, Theme.Body, new Rectangle(TextX, th + Theme.S(4), tw, Height - th), Theme.Sub, Wrap);
        }
    }

    /// <summary>Holds one page. Scrolls only when the page doesn't fit, which takes a very small screen.</summary>
    class ScrollHost : Panel
    {
        public ScrollHost() { AutoScroll = true; }

        void Fit()
        {
            foreach (Control c in Controls) if (c.Width != ClientSize.Width) c.Width = ClientSize.Width;
        }

        protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Fit(); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Fit(); }
    }

    /// <summary>Sidebar with one entry per page (owner-drawn, Windows 11 style).</summary>
    class NavBar : Control
    {
        public class Item { public string Glyph, Text; public bool Enabled = true; }

        public readonly List<Item> Items = new List<Item>();
        public event Action<int> Picked;
        int selected, hoverIx = -1;

        public NavBar()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            TabStop = true;
        }

        public int Selected { get { return selected; } set { selected = value; Invalidate(); } }

        Rectangle ItemRect(int i)
        {
            int h = Theme.S(36), pad = Theme.S(8);
            return new Rectangle(pad, Theme.S(12) + i * (h + Theme.S(4)), Width - pad * 2, h);
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        void Pick(int i)
        {
            if (i < 0 || i >= Items.Count || !Items[i].Enabled) return;
            var h = Picked;
            if (h != null) h(i);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hoverIx) { hoverIx = i; Invalidate(); }
            Cursor = i >= 0 && Items[i].Enabled ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hoverIx = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Pick(IndexAt(e.Location)); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int step = e.KeyCode == Keys.Down ? 1 : -1;
                for (int i = selected + step; i >= 0 && i < Items.Count; i += step)
                    if (Items[i].Enabled) { Pick(i); break; }
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                var r = ItemRect(i);
                bool sel = i == selected;
                if (sel || (i == hoverIx && it.Enabled))
                    Theme.FillRound(g, r, Theme.S(5), Color.FromArgb(sel ? 14 : 8, 0, 0, 0), Color.Empty, 0);
                if (sel)
                    Theme.FillRound(g, new Rectangle(r.Left, r.Top + (r.Height - Theme.S(16)) / 2, Theme.S(3), Theme.S(16)), Theme.S(1), Theme.Accent, Color.Empty, 0);
                Theme.Glyph(g, it.Glyph, 11.5f, new Rectangle(r.Left + Theme.S(10), r.Top, Theme.S(20), r.Height),
                    !it.Enabled ? Theme.Disabled : sel ? Theme.Accent : Theme.Sub);
                Theme.Draw(g, it.Text, sel ? Theme.Strong : Theme.Body, new Rectangle(r.Left + Theme.S(40), r.Top, r.Width - Theme.S(44), r.Height),
                    it.Enabled ? Theme.Text : Theme.Disabled, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (sel && Focused && ShowFocusCues) Theme.FillRound(g, r, Theme.S(5), Color.Transparent, Theme.Text, 2f);
            }
        }
    }

    /// <summary>Field-style button that opens a short list of choices.</summary>
    class ChoiceButton : Button
    {
        readonly List<KeyValuePair<int, string>> choices = new List<KeyValuePair<int, string>>();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        int value;
        bool hover;
        public event EventHandler ValueChanged;

        public ChoiceButton(int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(width, Theme.S(32));
            Cursor = Cursors.Hand;
            menu.Font = Theme.Body;
            menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };
        }

        public void Add(int v, string text)
        {
            choices.Add(new KeyValuePair<int, string>(v, text));
            var item = new ToolStripMenuItem(text) { Tag = v, ForeColor = Theme.Text };
            item.Click += delegate { Choose(v); };
            menu.Items.Add(item);
        }

        public int Value
        {
            get { return value; }
            set
            {
                this.value = value;
                Text = "";
                foreach (var c in choices) if (c.Key == value) Text = c.Value;
                foreach (ToolStripMenuItem m in menu.Items) m.Checked = (int)m.Tag == value;
                Invalidate();
            }
        }

        public void Choose(int v)
        {
            if (v == value) return;
            Value = v;
            var h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            menu.Show(this, new Point(0, Height + Theme.S(2)));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) menu.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Theme.FillRound(g, ClientRectangle, Theme.S(5), hover ? Color.FromArgb(0xFA, 0xFA, 0xFA) : Color.White, Theme.FieldBorder, 1f);
            Theme.Draw(g, Text, Theme.Body, new Rectangle(Theme.S(10), 0, Width - Theme.S(36), Height), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.Glyph(g, Theme.GChevron, 7.5f, new Rectangle(Width - Theme.S(28), 0, Theme.S(20), Height), Theme.Sub);
            if (Focused && ShowFocusCues) Theme.FillRound(g, ClientRectangle, Theme.S(5), Color.Transparent, Theme.Text, 2f);
        }

        class MenuColors : ProfessionalColorTable
        {
            public MenuColors() { UseSystemColors = false; }
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.KeyBorder; } }
            public override Color MenuItemBorder { get { return Theme.RowDown; } }
            public override Color MenuItemSelected { get { return Theme.RowDown; } }
            public override Color CheckBackground { get { return Theme.Card; } }
            public override Color CheckSelectedBackground { get { return Theme.RowDown; } }
            public override Color ButtonSelectedBorder { get { return Color.Transparent; } }
        }
    }
}
