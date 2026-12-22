using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InputLock
{
    /// <summary>
    /// The "locked" badge at the top of the screen: a semi-transparent white Fluent pill with a soft shadow, drawn as
    /// a per-pixel alpha layered window so the edges are smooth. Click-through and never takes focus.
    /// </summary>
    class Overlay : Form
    {
        /// <summary>
        /// How see-through the badge is (0.30 = 30% transparent). What's underneath stays visible, and the title still
        /// has 6.4:1 contrast on a white page; at 40% it drops to 4.5:1 and at 50% to 3.4:1.
        /// </summary>
        public const double Transparency = 0.30;
        static readonly byte BadgeAlpha = (byte)Math.Round(255 * (1 - Transparency));

        string title = "";
        string countdown = "";
        readonly Timer topTimer;

        static readonly Font TitleFont = new Font("Segoe UI Semibold", 10.5f);
        static readonly Font SubFont = new Font("Segoe UI", 9.5f);

        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "InputLock badge";
            topTimer = new Timer { Interval = 2000 };
            topTimer.Tick += delegate { KeepOnTop(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000   // WS_EX_LAYERED (per-pixel alpha)
                           | 0x00000080    // WS_EX_TOOLWINDOW: no taskbar / Alt+Tab entry
                           | 0x00000008    // WS_EX_TOPMOST
                           | 0x08000000    // WS_EX_NOACTIVATE
                           | 0x00000020;   // WS_EX_TRANSPARENT: clicks pass through
                return cp;
            }
        }

        public void ShowBadge(string text)
        {
            title = text;
            if (!Visible) Show();
            Push();
            KeepOnTop();
            topTimer.Start();
        }

        public void HideBadge()
        {
            topTimer.Stop();
            countdown = "";
            Hide();
        }

        public void SetCountdown(string text)
        {
            if (countdown == (text ?? "")) return;
            countdown = text ?? "";
            if (Visible) Push();
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        static int S(float v) { return Ui.S(v); }

        /// <summary>Renders the badge (also used for screenshots). It only ever says what is locked.</summary>
        public static Bitmap Render(string head, string countdownText)
        {
            string sub = countdownText ?? "";
            Color subColor = Theme.Sub;

            var fmt = StringFormat.GenericTypographic;
            fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            SizeF headSz, subSz, iconSz;
            Font iconFont = Theme.Icon(12.5f);
            string glyph = Theme.HasIcons ? Theme.GLock : "\U0001F512";
            using (var tmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(tmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                headSz = g.MeasureString(head, TitleFont, int.MaxValue, fmt);
                subSz = sub.Length > 0 ? g.MeasureString(sub, SubFont, int.MaxValue, fmt) : SizeF.Empty;
                iconSz = g.MeasureString(glyph, iconFont, int.MaxValue, fmt);
            }

            int margin = S(12);
            int h = S(42);
            int w = S(16) + (int)Math.Ceiling(iconSz.Width) + S(10) + (int)Math.Ceiling(headSz.Width)
                    + (sub.Length > 0 ? S(12) + (int)Math.Ceiling(subSz.Width) : 0) + S(20);

            var bmp = new Bitmap(w + margin * 2, h + margin * 2, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // soft shadow
                for (int i = margin; i >= 1; i--)
                {
                    int a = (int)(16.0 * Math.Pow((margin - i + 1) / (double)margin, 2));
                    var r = new RectangleF(margin - i, margin - i + S(2), w + i * 2, h + i * 2);
                    using (var p = Theme.Round(r, (h + i * 2) / 2f))
                    using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, a / 3 + 1), 0, 0, 0)))
                        g.FillPath(b, p);
                }

                var pill = new RectangleF(margin + 0.5f, margin + 0.5f, w - 1, h - 1);
                using (var p = Theme.Round(pill, (h - 1) / 2f))
                {
                    using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(0xDD, 0xDD, 0xDD), 1f)) g.DrawPath(pen, p);
                }

                float x = margin + S(16);
                float cy = margin + h / 2f;
                using (var b = new SolidBrush(Theme.Accent))
                    g.DrawString(glyph, iconFont, b, x, cy - iconSz.Height / 2f + S(1), fmt);
                x += iconSz.Width + S(10);
                using (var b = new SolidBrush(Theme.Text))
                    g.DrawString(head, TitleFont, b, x, cy - headSz.Height / 2f, fmt);
                x += headSz.Width;
                if (sub.Length > 0)
                {
                    x += S(12);
                    using (var b = new SolidBrush(subColor))
                        g.DrawString(sub, SubFont, b, x, cy - subSz.Height / 2f, fmt);
                }
            }
            return bmp;
        }

        /// <summary>Draws a rendered badge exactly as it appears on screen, transparency included (for screenshots).</summary>
        public static void DrawAsShown(Graphics g, Bitmap badge, int x, int y)
        {
            var cm = new ColorMatrix { Matrix33 = BadgeAlpha / 255f };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(badge, new Rectangle(x, y, badge.Width, badge.Height), 0, 0, badge.Width, badge.Height, GraphicsUnit.Pixel, ia);
            }
        }

        void Push()
        {
            if (!IsHandleCreated) CreateHandle();
            using (var bmp = Render(title, countdown))
            {
                Rectangle screen = Screen.PrimaryScreen.Bounds;
                int x = screen.Left + (screen.Width - bmp.Width) / 2;
                int y = screen.Top + S(2);
                SetBitmap(bmp, x, y);
            }
        }

        void SetBitmap(Bitmap bmp, int x, int y)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new POINT { x = 0, y = 0 };
                var dst = new POINT { x = x, y = y };
                var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = BadgeAlpha, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        void KeepOnTop()
        {
            if (!Visible || !IsHandleCreated) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc,
            ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    }
}
