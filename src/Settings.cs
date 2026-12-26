using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace InputLock
{
    /// <summary>A key plus modifier flags (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8).</summary>
    struct Hotkey
    {
        public uint Mods;
        public uint Vk;

        public Hotkey(uint mods, uint vk) { Mods = mods & 0xF; Vk = vk; }

        public static readonly Hotkey None = new Hotkey(0, 0);
        public bool IsEmpty { get { return Vk == 0; } }
        public bool HasStrongModifier { get { return (Mods & (Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN)) != 0; } }

        public bool SameAs(Hotkey o) { return Mods == o.Mods && Vk == o.Vk; }

        public override string ToString()
        {
            if (IsEmpty) return "None";
            var parts = new List<string>();
            if ((Mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((Mods & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((Mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((Mods & Native.MOD_WIN) != 0) parts.Add("Win");
            parts.Add(KeyName(Vk));
            return string.Join(" + ", parts.ToArray());
        }

        public static string KeyName(uint vk)
        {
            if ((vk >= 0x41 && vk <= 0x5A) || (vk >= 0x30 && vk <= 0x39)) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            switch (vk)
            {
                case 0x20: return "Space";
                case 0x0D: return "Enter";
                case 0x1B: return "Esc";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x13: return "Pause";
                case 0x91: return "Scroll Lock";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return ((Keys)vk).ToString();
        }

        public string Serialize() { return Mods.ToString(CultureInfo.InvariantCulture) + "," + Vk.ToString(CultureInfo.InvariantCulture); }

        public static Hotkey Parse(string s, Hotkey fallback)
        {
            if (s == null) return fallback;
            var p = s.Split(',');
            uint m, v;
            if (p.Length == 2 && uint.TryParse(p[0].Trim(), out m) && uint.TryParse(p[1].Trim(), out v))
                return new Hotkey(m, v);
            return fallback;
        }
    }

    class Settings
    {
        const int Iterations = 60000;

        public string FilePath;
        public Hotkey LockBoth = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT, 0x42);     // Ctrl+Alt+B
        public Hotkey LockKeyboard = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT, 0x4B); // Ctrl+Alt+K
        public Hotkey LockMouse = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT, 0x4D);    // Ctrl+Alt+M
        public Hotkey Unlock = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT, 0x55);       // Ctrl+Alt+U
        public string PwSalt = "";
        public string PwHash = "";
        public int PwIter = Iterations;
        public bool ShowBadge = true;
        public bool DisableTouchpad = true;
        public bool TestBeforeBoth = true;
        /// <summary>0 = never; otherwise every lock ends by itself after this many seconds.</summary>
        public int AutoUnlockSeconds = 0;
        /// <summary>0 = nothing to restore; otherwise the Touchpad restore mode left by a crash.</summary>
        public int TouchpadRestore = 0;

        public bool HasPassword { get { return PwHash.Length > 0 && PwSalt.Length > 0; } }

        public static string DefaultPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputLock", "settings.ini");
        }

        public static Settings Load(string path)
        {
            var s = new Settings();
            s.FilePath = path;
            try
            {
                if (!File.Exists(path)) return s;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int i = raw.IndexOf('=');
                    if (i <= 0) continue;
                    d[raw.Substring(0, i).Trim()] = raw.Substring(i + 1).Trim();
                }
                string v;
                s.LockBoth = Hotkey.Parse(Get(d, "LockBoth"), s.LockBoth);
                s.LockKeyboard = Hotkey.Parse(Get(d, "LockKeyboard"), s.LockKeyboard);
                s.LockMouse = Hotkey.Parse(Get(d, "LockMouse"), s.LockMouse);
                s.Unlock = Hotkey.Parse(Get(d, "Unlock"), s.Unlock);
                if (s.Unlock.IsEmpty) s.Unlock = new Hotkey(Native.MOD_CONTROL | Native.MOD_ALT, 0x55);
                s.PwSalt = Get(d, "PwSalt") ?? "";
                s.PwHash = Get(d, "PwHash") ?? "";
                int n;
                if ((v = Get(d, "PwIter")) != null && int.TryParse(v, out n) && n > 0) s.PwIter = n;
                s.ShowBadge = Get(d, "ShowBadge") != "0";
                s.DisableTouchpad = Get(d, "DisableTouchpad") != "0";
                s.TestBeforeBoth = Get(d, "TestBeforeBoth") != "0";
                if ((v = Get(d, "AutoUnlockSeconds")) != null && int.TryParse(v, out n) && n > 0 && n <= 3600) s.AutoUnlockSeconds = n;
                if ((v = Get(d, "TouchpadRestore")) != null && int.TryParse(v, out n)) s.TouchpadRestore = n;
            }
            catch { }
            return s;
        }

        static string Get(Dictionary<string, string> d, string k)
        {
            string v;
            return d.TryGetValue(k, out v) ? v : null;
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var sb = new StringBuilder();
                sb.AppendLine("; InputLock settings");
                sb.AppendLine("LockBoth=" + LockBoth.Serialize());
                sb.AppendLine("LockKeyboard=" + LockKeyboard.Serialize());
                sb.AppendLine("LockMouse=" + LockMouse.Serialize());
                sb.AppendLine("Unlock=" + Unlock.Serialize());
                sb.AppendLine("PwSalt=" + PwSalt);
                sb.AppendLine("PwHash=" + PwHash);
                sb.AppendLine("PwIter=" + PwIter.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("ShowBadge=" + (ShowBadge ? "1" : "0"));
                sb.AppendLine("DisableTouchpad=" + (DisableTouchpad ? "1" : "0"));
                sb.AppendLine("TestBeforeBoth=" + (TestBeforeBoth ? "1" : "0"));
                sb.AppendLine("AutoUnlockSeconds=" + AutoUnlockSeconds.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("TouchpadRestore=" + TouchpadRestore.ToString(CultureInfo.InvariantCulture));
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Back to a fresh install, without a password.</summary>
        public void Reset()
        {
            var d = new Settings();
            LockBoth = d.LockBoth;
            LockKeyboard = d.LockKeyboard;
            LockMouse = d.LockMouse;
            Unlock = d.Unlock;
            PwSalt = PwHash = "";
            PwIter = Iterations;
            ShowBadge = d.ShowBadge;
            DisableTouchpad = d.DisableTouchpad;
            TestBeforeBoth = d.TestBeforeBoth;
            AutoUnlockSeconds = d.AutoUnlockSeconds;
        }

        public void SetPassword(string pw)
        {
            var salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
            PwIter = Iterations;
            PwSalt = Convert.ToBase64String(salt);
            PwHash = Convert.ToBase64String(Derive(pw, salt, PwIter));
        }

        public bool VerifyPassword(string pw)
        {
            if (!HasPassword || string.IsNullOrEmpty(pw)) return false;
            try
            {
                byte[] salt = Convert.FromBase64String(PwSalt);
                byte[] want = Convert.FromBase64String(PwHash);
                byte[] got = Derive(pw, salt, PwIter);
                if (got.Length != want.Length) return false;
                int diff = 0;
                for (int i = 0; i < got.Length; i++) diff |= got[i] ^ want[i];
                return diff == 0;
            }
            catch { return false; }
        }

        static byte[] Derive(string pw, byte[] salt, int iter)
        {
            using (var k = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(pw), salt, iter, HashAlgorithmName.SHA256))
                return k.GetBytes(32);
        }
    }
}
