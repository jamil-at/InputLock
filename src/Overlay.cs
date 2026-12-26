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
    /// The "locked" badge at the top of the screen. It opens as a frosted-glass pill that says what is locked, then
    /// shrinks to a small see-through padlock so it isn't in the way. It never reacts to typing. Drawn as a per-pixel
    /// alpha layered window so the edges are smooth; click-through and never takes focus.
    /// </summary>
    class Overlay : Form
    {
        /// <summary>How see-through the white is (0.30 = 30%), both on the glass and on the padlock.</summary>
        public const double Transparency = 0.30;
        /// <summary>How long the full badge stays before it shrinks.</summary>
        public const int FullMs = 3000;
        const int ShrinkMs = 220;

        string title = "";
        string countdown = "";
        double shrink; // 0 = full badge, 1 = padlock
        Bitmap glass;  // blurred copy of what's behind the full badge; memory only, dropped once it has shrunk
        readonly Timer topTimer, holdTimer, shrinkTimer;
        readonly System.Diagnostics.Stopwatch shrinkClock = new System.Diagnostics.Stopwatch();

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
            holdTimer = new Timer { Interval = FullMs };
            holdTimer.Tick += delegate
            {
                holdTimer.Stop();
                shrinkClock.Restart();
                shrinkTimer.Start();
            };
            shrinkTimer = new Timer { Interval = 15 };
            shrinkTimer.Tick += delegate
            {
                double t = AnimationsOn() ? Math.Min(1, shrinkClock.ElapsedMilliseconds / (double)ShrinkMs) : 1;
                shrink = 1 - Math.Pow(1 - t, 3); // fast start, soft landing
                if (t >= 1) { shrinkTimer.Stop(); DropGlass(); }
                Push();
            };
        }

        /// <summary>The Windows setting "Animation effects".</summary>
        static bool AnimationsOn()
        {
            var on = new int[1];
            return !Native.SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, on, 0) || on[0] != 0;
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
            HideBadge();
            title = text;
            shrink = 0;
            using (var plain = Render(title, countdown, 0, null)) glass = CaptureGlass(Place(plain.Size, 0));
            Push(); // draw before showing, so nothing old flashes up
            Show();
            KeepOnTop();
            topTimer.Start();
            holdTimer.Start();
        }

        public void HideBadge()
        {
            topTimer.Stop();
            holdTimer.Stop();
            shrinkTimer.Stop();
            countdown = "";
            Hide();
            DropGlass();
        }

        void DropGlass()
        {
            if (glass != null) glass.Dispose();
            glass = null;
        }

        public void SetCountdown(string text)
        {
            if (countdown == (text ?? "")) return;
            countdown = text ?? "";
            if (Visible && shrink == 0) Push();
        }

        /// <summary>Where the badge goes: top centre of the main screen, and closer to the edge when it is small.</summary>
        static Rectangle Place(Size size, double shrink)
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            return new Rectangle(screen.Left + (screen.Width - size.Width) / 2, screen.Top + S(2) - (int)Math.Round(shrink * S(8)), size.Width, size.Height);
        }

        static Bitmap CaptureGlass(Rectangle r)
        {
            try
            {
                using (var shot = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    return Blur(shot);
                }
            }
            catch { return null; } // no picture available: the badge is then plain see-through white
        }

        /// <summary>Strong, smooth blur: three box blurs on a half-size copy.</summary>
        public static Bitmap Blur(Bitmap src)
        {
            int w = Math.Max(1, src.Width / 2), h = Math.Max(1, src.Height / 2);
            var small = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            try
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(src, new Rectangle(0, 0, w, h));
                }
                var all = new Rectangle(0, 0, w, h);
                var data = small.LockBits(all, ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
                var a = new int[w * h];
                var b = new int[w * h];
                Marshal.Copy(data.Scan0, a, 0, a.Length);
                int radius = Math.Max(2, S(5));
                for (int pass = 0; pass < 3; pass++)
                {
                    BoxBlur(a, b, w, h, 1, w, radius);  // along rows
                    BoxBlur(b, a, h, w, w, 1, radius);  // along columns
                }
                Marshal.Copy(a, 0, data.Scan0, a.Length);
                small.UnlockBits(data);

                var full = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppRgb);
                using (var g = Graphics.FromImage(full))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY); // clean edges
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(small, new Rectangle(0, 0, full.Width, full.Height), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
                return full;
            }
            finally { small.Dispose(); }
        }

        /// <summary>Blurs `lines` lines of `length` pixels; step/lineStep say how to walk through the array.</summary>
        static void BoxBlur(int[] src, int[] dst, int length, int lines, int step, int lineStep, int radius)
        {
            int n = radius * 2 + 1;
            for (int l = 0; l < lines; l++)
            {
                int start = l * lineStep, red = 0, green = 0, blue = 0;
                for (int i = -radius; i <= radius; i++)
                {
                    int c = src[start + Math.Min(length - 1, Math.Max(0, i)) * step];
                    red += (c >> 16) & 255; green += (c >> 8) & 255; blue += c & 255;
                }
                for (int i = 0; i < length; i++)
                {
                    dst[start + i * step] = (255 << 24) | ((red / n) << 16) | ((green / n) << 8) | (blue / n);
                    int add = src[start + Math.Min(length - 1, i + radius + 1) * step];
                    int sub = src[start + Math.Max(0, i - radius) * step];
                    red += ((add >> 16) & 255) - ((sub >> 16) & 255);
                    green += ((add >> 8) & 255) - ((sub >> 8) & 255);
                    blue += (add & 255) - (sub & 255);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        static int S(float v) { return Ui.S(v); }

        /// <summary>
        /// Renders the badge (also used for screenshots). It only ever says what is locked. `shrink` goes from 0 (full
        /// badge) to 1 (padlock); `glass` is the blurred background, the size of the full badge, or null for none.
        /// </summary>
        public static Bitmap Render(string head, string countdownText, double shrink, Bitmap glass)
        {
            string sub = countdownText ?? "";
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
            int fullW = S(16) + (int)Math.Ceiling(iconSz.Width) + S(10) + (int)Math.Ceiling(headSz.Width)
                    + (sub.Length > 0 ? S(12) + (int)Math.Ceiling(subSz.Width) : 0) + S(20);
            int h = Mix(S(42), S(24), shrink);
            int w = Math.Max(h, Mix(fullW, S(24), shrink));
            double textAlpha = Math.Max(0, 1 - shrink * 2.5);       // the words go first
            double inkAlpha = 1 - shrink * Transparency;            // the padlock ends up as see-through as its circle
            double shadow = 1 - shrink * 0.5;

            var bmp = new Bitmap(w + margin * 2, h + margin * 2, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // soft shadow, only around the pill so it doesn't darken the see-through part
                var pill = new RectangleF(margin + 0.5f, margin + 0.5f, w - 1, h - 1);
                using (var shape = Theme.Round(pill, (h - 1) / 2f))
                {
                    g.SetClip(shape, CombineMode.Exclude);
                    int reach = Mix(margin, S(6), shrink);
                    for (int i = reach; i >= 1; i--)
                    {
                        int a = (int)(16.0 * shadow * Math.Pow((reach - i + 1) / (double)reach, 2));
                        var r = new RectangleF(margin - i, margin - i + S(2) * (float)(1 - shrink / 2), w + i * 2, h + i * 2);
                        using (var p = Theme.Round(r, (h + i * 2) / 2f))
                        using (var b = new SolidBrush(Color.FromArgb(a / 3 + 1, 0, 0, 0)))
                            g.FillPath(b, p);
                    }
                    g.ResetClip();

                    if (glass != null && shrink < 1)
                        using (var cm = new ImageAttributes())
                        {
                            cm.SetColorMatrix(new ColorMatrix { Matrix33 = (float)(1 - shrink) });
                            cm.SetWrapMode(WrapMode.TileFlipXY);
                            // The glass was taken for the full badge, so take its middle part while shrinking.
                            var part = new Rectangle((glass.Width - bmp.Width) / 2, 0, bmp.Width, bmp.Height);
                            using (var tb = new TextureBrush(glass, new Rectangle(0, 0, glass.Width, glass.Height), cm))
                            {
                                tb.TranslateTransform(-part.X, 0);
                                g.FillPath(tb, shape);
                            }
                        }
                    using (var b = new SolidBrush(Alpha(Color.White, 1 - Transparency))) g.FillPath(b, shape);
                    using (var pen = new Pen(Alpha(Color.FromArgb(0xDD, 0xDD, 0xDD), inkAlpha), 1f)) g.DrawPath(pen, shape);
                }

                // padlock: from the left end of the badge to the middle of the circle
                float cy = margin + h / 2f;
                float iconX = margin + (float)((S(16) + iconSz.Width / 2f) * (1 - shrink) + w / 2f * shrink);
                float scale = (float)(1 - shrink * 0.32);
                var state = g.Save();
                g.TranslateTransform(iconX, cy + S(1) * (float)(1 - shrink / 2));
                g.ScaleTransform(scale, scale);
                using (var b = new SolidBrush(Alpha(Theme.Accent, inkAlpha)))
                    g.DrawString(glyph, iconFont, b, -iconSz.Width / 2f, -iconSz.Height / 2f, fmt);
                g.Restore(state);

                if (textAlpha > 0)
                {
                    using (var clip = Theme.Round(pill, (h - 1) / 2f)) g.SetClip(clip);
                    float x = margin + S(16) + iconSz.Width + S(10);
                    using (var b = new SolidBrush(Alpha(Theme.Text, textAlpha)))
                        g.DrawString(head, TitleFont, b, x, cy - headSz.Height / 2f, fmt);
                    if (sub.Length > 0)
                        using (var b = new SolidBrush(Alpha(Theme.Sub, textAlpha)))
                            g.DrawString(sub, SubFont, b, x + headSz.Width + S(12), cy - subSz.Height / 2f, fmt);
                }
            }
            return bmp;
        }

        static int Mix(int from, int to, double t) { return (int)Math.Round(from + (to - from) * t); }
        static Color Alpha(Color c, double a) { return Color.FromArgb((int)Math.Round(255 * a), c); }

#if TESTBUILD
        /// <summary>True once only the padlock is left.</summary>
        public bool IsSmall { get { return Visible && shrink >= 1; } }

        /// <summary>Draws the badge on a picture exactly as it would look on screen there (for screenshots).</summary>
        public static void DrawAsShown(Graphics g, Bitmap canvas, string text, double shrink)
        {
            using (var plain = Render(text, "", 0, null))
            using (var area = new Bitmap(plain.Width, plain.Height))
            {
                using (var ag = Graphics.FromImage(area)) ag.DrawImage(canvas, -(canvas.Width - plain.Width) / 2, -S(2));
                using (var glass = Blur(area))
                using (var badge = Render(text, "", shrink, glass))
                    g.DrawImage(badge, new Rectangle((canvas.Width - badge.Width) / 2, S(2) - (int)Math.Round(shrink * S(8)), badge.Width, badge.Height));
            }
        }
#endif

        void Push()
        {
            if (!IsHandleCreated) CreateHandle();
            using (var bmp = Render(title, countdown, shrink, glass))
            {
                Rectangle r = Place(bmp.Size, shrink);
                SetBitmap(bmp, r.X, r.Y);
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
                var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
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
