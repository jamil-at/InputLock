// Draws the padlock icons used by InputLock and writes them as multi-size .ico files.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcons
{
    static void Main(string[] args)
    {
        string dir = args[0];
        Directory.CreateDirectory(dir);
        Color blue = Color.FromArgb(37, 99, 235), red = Color.FromArgb(220, 68, 45);
        Write(Path.Combine(dir, "app.ico"), false, blue, new[] { 16, 20, 24, 32, 40, 48, 64, 256 });
        Write(Path.Combine(dir, "tray_open.ico"), true, blue, new[] { 16, 20, 24, 32, 40, 48, 64 });
        Write(Path.Combine(dir, "tray_locked.ico"), false, red, new[] { 16, 20, 24, 32, 40, 48, 64 });
        using (var b = Draw(256, false, blue)) b.Save(Path.Combine(dir, "app_preview.png"));
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        float d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static Bitmap Draw(int s, bool open, Color body)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pw = Math.Max(2f, s * 0.13f);
            float sw = s * 0.44f;               // shackle width
            float sx = (s - sw) / 2f;
            float bodyTop = s * 0.44f;
            float lift = open ? s * 0.12f : 0f;
            float arcTop = s * 0.06f + pw / 2f - (open ? 0 : 0) + (open ? 0 : s * 0.04f);
            if (open) arcTop = s * 0.02f + pw / 2f;
            float arcMid = arcTop + sw / 2f;

            using (var pen = new Pen(Color.FromArgb(120, 126, 138), pw))
            {
                pen.StartCap = LineCap.Flat;
                pen.EndCap = LineCap.Flat;
                var path = new GraphicsPath();
                path.AddLine(sx, bodyTop + pw * 0.3f, sx, arcMid);
                path.AddArc(sx, arcTop, sw, sw, 180, 180);
                float rightBottom = open ? arcMid + s * 0.05f : bodyTop + pw * 0.3f;
                path.AddLine(sx + sw, arcMid, sx + sw, rightBottom);
                if (open)
                {
                    var m = new Matrix();
                    m.Translate(0, -lift * 0.2f);
                    path.Transform(m);
                }
                g.DrawPath(pen, path);
            }

            var bodyRect = new RectangleF(s * 0.14f, bodyTop, s * 0.72f, s * 0.52f);
            using (var p = Round(bodyRect, s * 0.11f))
            using (var br = new LinearGradientBrush(bodyRect, Lighten(body, 0.18f), body, LinearGradientMode.Vertical))
                g.FillPath(br, p);

            float cx = s * 0.5f, cy = bodyTop + bodyRect.Height * 0.42f, r = Math.Max(1.2f, s * 0.065f);
            using (var w = new SolidBrush(Color.White))
            {
                g.FillEllipse(w, cx - r, cy - r, r * 2, r * 2);
                if (s >= 24)
                    g.FillRectangle(w, cx - r * 0.45f, cy, r * 0.9f, bodyRect.Height * 0.25f);
            }
        }
        return bmp;
    }

    static Color Lighten(Color c, float f)
    {
        return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f));
    }

    static byte[] Dib(Bitmap b)
    {
        int s = b.Width;
        int maskRow = ((s + 31) / 32) * 4;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = s - 1; y >= 0; y--)
            for (int x = 0; x < s; x++)
            {
                Color c = b.GetPixel(x, y);
                w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
            }
        w.Write(new byte[maskRow * s]);
        return ms.ToArray();
    }

    static void Write(string path, bool open, Color body, int[] sizes)
    {
        var images = new List<byte[]>();
        foreach (int s in sizes)
            using (var b = Draw(s, open, body))
            {
                if (s >= 256)
                {
                    var ms = new MemoryStream();
                    b.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }
                else images.Add(Dib(b));
            }
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) w.Write(img);
        }
    }
}
