// Automated end-to-end test for InputLock.
// Installs its own low-level hooks BEFORE InputLock starts, so InputLock's hooks run first. Test input is
// injected with a marker; the harness records marked events that InputLock let through and then swallows
// them, so no test keystroke or click ever reaches a real app.
// Usage: LockTest.exe <path\InputLock.exe> <work dir>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static class LockTest
{
    static readonly IntPtr MARK = new IntPtr(0x1F2026);
    static readonly object gate = new object();
    static readonly List<string> got = new List<string>();
    static readonly ManualResetEvent hooksReady = new ManualResetEvent(false);
    static LowLevelProc kbProc = KbProc, msProc = MsProc;
    static string exe, work, cfg;
    static readonly List<Process> started = new List<Process>();
    static int failures, passes;

    static int Main(string[] args)
    {
        exe = Path.GetFullPath(args[0]);
        work = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(work);
        bool? tpBefore = TouchpadEnabled();
        { var q = new int[11]; q[0] = 1; if (SystemParametersInfo(0xAE, 44, q, 0)) origSettings = q[4]; }
        Console.WriteLine("Touchpad active before test: " + (tpBefore.HasValue ? tpBefore.Value.ToString() : "no touchpad"));

        var t = new Thread(HookThread) { IsBackground = true };
        t.Start();
        hooksReady.WaitOne();
        try { Run(tpBefore); }
        catch (Exception ex) { Fail("harness exception: " + ex.Message); }
        finally
        {
            // Only ever stop the copies this harness started itself, never one the user is running.
            foreach (var p in started) { try { if (!p.HasExited) p.Kill(); } catch { } }
            if (tpBefore == true && TouchpadEnabled() == false) { SetTouchpad(true); Console.WriteLine("!! touchpad was re-enabled by the harness"); }
        }
        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "ALL " + passes + " CHECKS PASSED" : failures + " FAILED, " + passes + " passed");
        return failures;
    }

    static void Run(bool? tpBefore)
    {
        cfg = Path.Combine(work, "test.ini");
        if (File.Exists(cfg)) File.Delete(cfg);
        Process.Start(exe, "--test --set-password test1234 --config \"" + cfg + "\"").WaitForExit();
        Check("test config with password created", File.Exists(cfg));

        Clear(); Key(0x87); Sleep(150);
        Check("harness sees its own marked keys", Has("D87") && Has("U87"));

        // ---- 1. Keyboard-only lock ----
        Console.WriteLine("\n[1] Keyboard lock");
        string log = NewLog("kb");
        var p = Launch("keyboard", 20, true, log);
        Check("locked", WaitLog(log, "LOCKED Keyboard", 5000));
        Clear(); Key(0x87); Key(0x41); Sleep(200);
        Check("keys are blocked", !Has("D87") && !Has("U87") && !Has("D41"));
        Clear(); MouseMove(); Sleep(150);
        Check("mouse still works", Has("M200"));
        Type("999999"); Key(0x0D);
        Check("wrong password is rejected", WaitLog(log, "WRONG", 4000) && !LogHas(log, "UNLOCKED"));
        Type("test1234"); Key(0x0D);
        Check("typed password + Enter unlocks", WaitLog(log, "UNLOCKED reason=password", 4000));
        Check("process exited", p.WaitForExit(4000));
        Clear(); Key(0x87); Sleep(150);
        Check("keys flow again after unlock", Has("D87"));

        // ---- 2. Full lock, held key, unlock combo ----
        Console.WriteLine("\n[2] Keyboard + mouse lock");
        Clear(); KeyDown(0x86); Sleep(100);
        log = NewLog("both");
        p = Launch("both", 20, true, log);
        Check("locked", WaitLog(log, "LOCKED Both", 5000));
        Clear(); KeyUp(0x86); Sleep(150);
        Check("key held before the lock is released normally (no stuck keys)", Has("U86"));
        Clear(); Key(0x87); MouseMove(); MouseClick(); Sleep(250);
        Check("keys, mouse moves and clicks are blocked", !Has("D87") && !Has("M200") && !Has("M201") && !Has("M202"));
        Clear(); Key(0x55); Sleep(150);
        Check("U alone does not unlock", !LogHas(log, "UNLOCKED"));
        Combo();
        Check("Ctrl+Alt+U unlocks", WaitLog(log, "UNLOCKED reason=combo", 4000));
        Check("process exited", p.WaitForExit(4000));
        Clear(); MouseMove(); Sleep(150);
        Check("mouse flows again after unlock", Has("M200"));

        // ---- 3. Mouse-only lock with touchpad ----
        Console.WriteLine("\n[3] Mouse & touchpad lock");
        log = NewLog("mouse");
        p = Launch("mouse", 20, false, log);
        Check("locked", WaitLog(log, "LOCKED Mouse", 5000));
        if (tpBefore == true) Check("touchpad switched off", TouchpadEnabled() == false);
        Clear(); Key(0x87); MouseMove(); Sleep(200);
        Check("keyboard works, mouse blocked", Has("D87") && !Has("M200"));
        Clear(); Combo();
        Check("Ctrl+Alt+U unlocks", WaitLog(log, "UNLOCKED reason=combo", 4000));
        Sleep(100);
        Check("combo key itself is swallowed, modifiers pass", !Has("D55") && Has("DA2"));
        Check("process exited", p.WaitForExit(4000));
        if (tpBefore == true) Check("touchpad switched back on", TouchpadEnabled() == true);

        // ---- 4. Automatic unlock (3 s, set by hand; the app offers whole minutes) ----
        Console.WriteLine("\n[4] Automatic unlock");
        File.AppendAllText(cfg, "AutoUnlockSeconds=3" + Environment.NewLine);
        log = NewLog("timer");
        var clock = Stopwatch.StartNew();
        p = Launch("both", 20, true, log);
        Check("locked", WaitLog(log, "LOCKED Both", 5000));
        clock.Restart();
        Check("unlocks by itself after 3 s", WaitLog(log, "UNLOCKED reason=timer", 7000) && clock.ElapsedMilliseconds > 2500);
        Check("process exited", p.WaitForExit(4000));
        Clear(); Key(0x87); MouseMove(); Sleep(150);
        Check("keyboard and mouse flow again", Has("D87") && Has("M200"));
        File.AppendAllText(cfg, "AutoUnlockSeconds=0" + Environment.NewLine);

        if (Environment.GetCommandLineArgs().Length > 3 && Environment.GetCommandLineArgs()[3] == "--release") return;

        // ---- 5. Safety auto-unlock ----
        Console.WriteLine("\n[5] Safety auto-unlock (test build)");
        log = NewLog("safety");
        p = Launch("both", 3, true, log);
        Check("locked", WaitLog(log, "LOCKED Both", 5000));
        Check("auto-unlocks after 3 s", WaitLog(log, "UNLOCKED reason=safety", 7000));
        p.WaitForExit(4000);

        // ---- 6. The window: setup, password, combo, shortcuts, full-lock check, badge ----
        Console.WriteLine("\n[6] Window (test build)");
        string uiCfg = Path.Combine(work, "window.ini"), result = NewLog("window");
        if (File.Exists(uiCfg)) File.Delete(uiCfg);
        p = Process.Start(exe, "--test --no-touchpad --config \"" + uiCfg + "\" --selftest \"" + result + "\"");
        started.Add(p);
        Check("finished", p.WaitForExit(60000) && File.Exists(result));
        if (File.Exists(result))
            foreach (var line in File.ReadAllLines(result)) Check(line.Substring(6), line.StartsWith("PASS"));
    }

    // ---------- helpers ----------

    static string NewLog(string name)
    {
        string l = Path.Combine(work, name + ".log");
        if (File.Exists(l)) File.Delete(l);
        return l;
    }

    static Process Launch(string scope, int safety, bool noTouchpad, string log)
    {
        string a = "--test --config \"" + cfg + "\" --log \"" + log + "\" --lock " + scope + " --safety " + safety + " --exit-on-unlock" + (noTouchpad ? " --no-touchpad" : "");
        var p = Process.Start(exe, a);
        started.Add(p);
        return p;
    }

    static bool LogHas(string log, string text)
    {
        try { return File.Exists(log) && File.ReadAllText(log).Contains(text); } catch { return false; }
    }

    static bool WaitLog(string log, string text, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { if (LogHas(log, text)) return true; Sleep(50); }
        return false;
    }

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + name);
        if (ok) passes++; else failures++;
    }

    static void Fail(string name) { Check(name, false); }
    static void Sleep(int ms) { Thread.Sleep(ms); }
    static void Clear() { lock (gate) got.Clear(); }
    static bool Has(string e) { lock (gate) return got.Contains(e); }

    static void Type(string s) { foreach (char c in s) Key(char.ToUpperInvariant(c)); }
    static void Key(int vk) { KeyDown(vk); KeyUp(vk); }
    static void Combo() { KeyDown(0xA2); KeyDown(0xA4); Key(0x55); KeyUp(0xA4); KeyUp(0xA2); Sleep(100); }

    static void KeyDown(int vk) { SendKey(vk, false); }
    static void KeyUp(int vk) { SendKey(vk, true); }

    static void SendKey(int vk, bool up)
    {
        var i = new INPUT { type = 1 };
        i.u.ki = new KEYBDINPUT { wVk = (ushort)vk, wScan = (ushort)MapVirtualKey((uint)vk, 0), dwFlags = up ? 2u : 0u, dwExtraInfo = MARK };
        SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
        Thread.Sleep(15);
    }

    static void SendMouse(uint flags, int dx)
    {
        var i = new INPUT { type = 0 };
        i.u.mi = new MOUSEINPUT { dx = dx, dy = 0, dwFlags = flags, dwExtraInfo = MARK };
        SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
        Thread.Sleep(15);
    }

    static void MouseMove() { SendMouse(0x1, 1); SendMouse(0x1, -1); }
    static void MouseClick() { SendMouse(0x2, 0); SendMouse(0x4, 0); }

    static void HookThread()
    {
        IntPtr mod = GetModuleHandle(null);
        IntPtr hk = SetWindowsHookEx(13, kbProc, mod, 0);
        IntPtr hm = SetWindowsHookEx(14, msProc, mod, 0);
        if (hk == IntPtr.Zero || hm == IntPtr.Zero) Console.WriteLine("!! harness hooks failed");
        hooksReady.Set();
        MSG m;
        while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
    }

    static IntPtr KbProc(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(KBDLLHOOKSTRUCT));
            if (k.dwExtraInfo == MARK)
            {
                int msg = (int)w;
                lock (gate) got.Add((msg == 0x100 || msg == 0x104 ? "D" : "U") + k.vkCode.ToString("X2"));
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(IntPtr.Zero, n, w, l);
    }

    static IntPtr MsProc(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0)
        {
            var s = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(MSLLHOOKSTRUCT));
            if (s.dwExtraInfo == MARK)
            {
                lock (gate) got.Add("M" + ((int)w).ToString("X"));
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(IntPtr.Zero, n, w, l);
    }

    static bool? TouchpadEnabled()
    {
        var p = new int[11]; p[0] = 1;
        if (!SystemParametersInfo(0xAE, 44, p, 0) || (p[3] & 1) == 0) return null;
        return (p[3] & 16) != 0; // touchpadActive
    }

    static int origSettings = -1;
    static void SetTouchpad(bool on)
    {
        var p = new int[11]; p[0] = 1;
        if (!SystemParametersInfo(0xAE, 44, p, 0)) return;
        if (on) { p[3] |= 8; if (origSettings >= 0) p[4] = origSettings; } else p[3] &= ~8;
        p[0] = 1;
        SystemParametersInfo(0xAF, 44, p, 0);
    }

    // ---------- interop ----------
    delegate IntPtr LowLevelProc(int n, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, LowLevelProc fn, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint b, [In, Out] int[] p, uint c);
}
