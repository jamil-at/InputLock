using System;
using System.IO;
using System.Reflection;

namespace InputLock
{
    /// <summary>
    /// Turns a precision touchpad off and on through SPI_GET/SETTOUCHPADPARAMETERS (Windows 11).
    /// This also stops gestures, which the mouse hook alone may not catch. No admin rights needed.
    /// </summary>
    static class Touchpad
    {
        const uint SPI_GETTOUCHPADPARAMETERS = 0x00AE;
        const uint SPI_SETTOUCHPADPARAMETERS = 0x00AF;
        const uint Size = 44;            // sizeof(TOUCHPAD_PARAMETERS) v1
        const int FlagsIndex = 3;        // first bitfield DWORD
        const int PresentBit = 1 << 0;
        const int ExternalMouseBit = 1 << 2;
        const int EnabledBit = 1 << 3;
        const int ActiveBit = 1 << 4;
        const int SettingsIndex = 4;     // second bitfield DWORD (user settings)
        const int AllowActiveWithMouseBit = 1 << 0;

        public const int ModeNone = 0, ModeLive = 1, ModePersisted = 2, ModeMousePresent = 3;

        static bool Get(int[] p)
        {
            Array.Clear(p, 0, p.Length);
            p[0] = 1; // TOUCHPAD_PARAMETERS_LATEST_VERSION
            try { return Native.SystemParametersInfo(SPI_GETTOUCHPADPARAMETERS, Size, p, 0); }
            catch { return false; }
        }

        static bool Set(int[] p, uint winIni)
        {
            p[0] = 1;
            try { return Native.SystemParametersInfo(SPI_SETTOUCHPADPARAMETERS, Size, p, winIni); }
            catch { return false; }
        }

        public static bool IsPresent()
        {
            var p = new int[11];
            return Get(p) && (p[FlagsIndex] & PresentBit) != 0;
        }

        /// <summary>null if unknown / no touchpad.</summary>
        public static bool? IsEnabled()
        {
            var p = new int[11];
            if (!Get(p) || (p[FlagsIndex] & PresentBit) == 0) return null;
            return (p[FlagsIndex] & EnabledBit) != 0;
        }

        /// <summary>Disables the touchpad. Returns the mode needed to restore it, or ModeNone if nothing was changed.</summary>
        public static int Disable()
        {
            var p = new int[11];
            if (!Get(p) || (p[FlagsIndex] & PresentBit) == 0 || (p[FlagsIndex] & EnabledBit) == 0) return ModeNone;

            // Prefer a live-only change: if InputLock were to crash, signing out or rebooting brings the touchpad back.
            p[FlagsIndex] &= ~EnabledBit;
            if (Set(p, 0) && IsEnabled() == false) return ModeLive;

            Get(p);
            p[FlagsIndex] &= ~EnabledBit;
            if (Set(p, 0x3 /* SPIF_UPDATEINIFILE | SPIF_SENDCHANGE */) && IsEnabled() == false) return ModePersisted;

            // Some machines ignore the "enabled" switch. If Windows sees a mouse connected, turning off
            // "Leave touchpad on when a mouse is connected" makes the touchpad inactive instead.
            Get(p);
            if ((p[FlagsIndex] & ExternalMouseBit) != 0 && (p[SettingsIndex] & AllowActiveWithMouseBit) != 0)
            {
                p[SettingsIndex] &= ~AllowActiveWithMouseBit;
                if (Set(p, 0))
                {
                    Get(p);
                    if ((p[FlagsIndex] & ActiveBit) == 0) return ModeMousePresent;
                    Enable(ModeMousePresent);
                }
            }
            return ModeNone;
        }

        public static bool Enable(int mode)
        {
            if (mode == ModeNone) return true;
            var p = new int[11];
            if (!Get(p)) return false;
            if (mode == ModeMousePresent)
            {
                p[SettingsIndex] |= AllowActiveWithMouseBit;
                return Set(p, 0);
            }
            p[FlagsIndex] |= EnabledBit;
            return Set(p, mode == ModePersisted ? 0x3u : 0u);
        }
    }

    /// <summary>Creates/removes a Start menu shortcut for the portable exe (no installer needed).</summary>
    static class StartMenu
    {
        public static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "InputLock.lnk"); }
        }

        /// <summary>Used only when rendering screenshots, so they look the same on every machine.</summary>
        public static bool IgnoreExisting { get; set; }

        public static bool Exists { get { return !IgnoreExisting && File.Exists(ShortcutPath); } }

        public static void Create(string exePath)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exePath });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exePath) });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Lock your keyboard, mouse and touchpad" });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exePath + ",0" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }

        public static void Remove()
        {
            if (Exists) File.Delete(ShortcutPath);
        }

        static string Target()
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
            return (string)lnk.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
        }

        /// <summary>If the exe was moved and the old shortcut now points nowhere, point it here.</summary>
        public static void RepairIfMoved(string exePath)
        {
            try
            {
                if (!Exists) return;
                string target = Target();
                if (string.Equals(target, exePath, StringComparison.OrdinalIgnoreCase)) return;
                if (string.IsNullOrEmpty(target) || !File.Exists(target)) Create(exePath);
            }
            catch { }
        }
    }
}
