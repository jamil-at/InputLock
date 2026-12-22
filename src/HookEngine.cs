using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace InputLock
{
    /// <summary>
    /// Owns the low-level keyboard and mouse hooks. They live on a dedicated thread with its own
    /// message loop, so hook callbacks are never delayed by the UI (Windows silently drops hooks that
    /// are too slow, which would unlock input).
    /// </summary>
    class HookEngine
    {
        public const int KbOff = 0, KbWatch = 1, KbBlock = 2;
        const uint MSG_APPLY = Native.WM_APP + 1;
        const int MaxTyped = 128;

        /// <summary>Raised off the UI thread. Argument is the reason ("combo" or "password").</summary>
        public event Action<string> UnlockRequested;
        /// <summary>Raised off the UI thread when Enter was pressed with a wrong password.</summary>
        public event Action WrongPassword;
        public Func<string, bool> Verifier;

        Thread thread;
        uint threadId;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly AutoResetEvent applied = new AutoResetEvent(false);

        volatile int kbMode;
        volatile bool msBlock;
        volatile bool applyOk;
        volatile uint comboMods, comboVk;

        IntPtr kbHook = IntPtr.Zero, msHook = IntPtr.Zero, winEvt = IntPtr.Zero;
        UIntPtr timerId = UIntPtr.Zero;
        Native.LowLevelProc kbProc, msProc;
        Native.WinEventProc weProc;

        readonly bool[] down = new bool[256];
        readonly bool[] blockedDown = new bool[256];
        int blockedButtons;
        IntPtr[] layouts = new IntPtr[0];
        StringBuilder[] buffers = new StringBuilder[0];
        int verifying;

        public void Start()
        {
            kbProc = KbProc;
            msProc = MsProc;
            weProc = OnWinEvent;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "InputLock hooks";
            thread.Priority = ThreadPriority.Highest;
            thread.Start();
            ready.WaitOne();
        }

        public void Stop()
        {
            if (thread == null) return;
            Native.PostThreadMessage(threadId, (uint)Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(2000);
            thread = null;
        }

        public void SetCombo(Hotkey h)
        {
            comboMods = h.Mods & 0xF;
            comboVk = h.Vk;
        }

        /// <summary>Installs/removes hooks to match the requested state. Returns false if a hook could not be installed.</summary>
        public bool Apply(int keyboardMode, bool blockMouse)
        {
            if (thread == null) return false;
            kbMode = keyboardMode;
            msBlock = blockMouse;
            applied.Reset();
            if (!Native.PostThreadMessage(threadId, MSG_APPLY, IntPtr.Zero, IntPtr.Zero)) return false;
            if (!applied.WaitOne(3000)) return false;
            return applyOk;
        }

        void Run()
        {
            threadId = Native.GetCurrentThreadId();
            Native.MSG m;
            Native.PeekMessage(out m, IntPtr.Zero, 0, 0, 0); // force creation of the thread's message queue
            winEvt = Native.SetWinEventHook(Native.EVENT_SYSTEM_DESKTOPSWITCH, Native.EVENT_SYSTEM_DESKTOPSWITCH,
                IntPtr.Zero, weProc, 0, 0, 0);
            ready.Set();
            while (Native.GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
            {
                if (m.message == MSG_APPLY)
                {
                    try { applyOk = ApplyNow(); } catch { applyOk = false; }
                    applied.Set();
                }
                else if (m.message == Native.WM_TIMER)
                {
                    try { Rehook(); } catch { }
                }
            }
            Unhook(ref kbHook);
            Unhook(ref msHook);
            if (winEvt != IntPtr.Zero) Native.UnhookWinEvent(winEvt);
        }

        bool ApplyNow()
        {
            bool ok = true;
            if (kbMode != KbOff)
            {
                if (kbHook == IntPtr.Zero)
                {
                    ResetKeyboardState();
                    kbHook = Install(Native.WH_KEYBOARD_LL, kbProc);
                    ok &= kbHook != IntPtr.Zero;
                }
                ResetTyping();
            }
            else Unhook(ref kbHook);

            if (msBlock)
            {
                if (msHook == IntPtr.Zero)
                {
                    blockedButtons = 0;
                    msHook = Install(Native.WH_MOUSE_LL, msProc);
                    ok &= msHook != IntPtr.Zero;
                }
            }
            else Unhook(ref msHook);

            bool any = kbHook != IntPtr.Zero || msHook != IntPtr.Zero;
            if (any && timerId == UIntPtr.Zero) timerId = Native.SetTimer(IntPtr.Zero, UIntPtr.Zero, 5000, IntPtr.Zero);
            if (!any && timerId != UIntPtr.Zero)
            {
                Native.KillTimer(IntPtr.Zero, timerId);
                timerId = UIntPtr.Zero;
            }
            return ok;
        }

        static IntPtr Install(int id, Native.LowLevelProc proc)
        {
            return Native.SetWindowsHookEx(id, proc, Native.GetModuleHandle(null), 0);
        }

        static void Unhook(ref IntPtr h)
        {
            if (h != IntPtr.Zero) Native.UnhookWindowsHookEx(h);
            h = IntPtr.Zero;
        }

        /// <summary>
        /// Re-installs active hooks every few seconds. If Windows ever removed a hook (e.g. after a
        /// timeout), this puts it back. The new hook is installed before the old one is removed, so
        /// there is no gap.
        /// </summary>
        void Rehook()
        {
            if (kbHook != IntPtr.Zero)
            {
                IntPtr n = Install(Native.WH_KEYBOARD_LL, kbProc);
                if (n != IntPtr.Zero) { Unhook(ref kbHook); kbHook = n; }
            }
            if (msHook != IntPtr.Zero)
            {
                IntPtr n = Install(Native.WH_MOUSE_LL, msProc);
                if (n != IntPtr.Zero) { Unhook(ref msHook); msHook = n; }
            }
        }

        void ResetKeyboardState()
        {
            for (int vk = 1; vk < 256; vk++)
            {
                down[vk] = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
                blockedDown[vk] = false;
            }
        }

        void ResetTyping()
        {
            try
            {
                int n = Native.GetKeyboardLayoutList(0, null);
                var list = new IntPtr[Math.Max(n, 0)];
                if (n > 0) Native.GetKeyboardLayoutList(n, list);
                layouts = list;
            }
            catch { layouts = new IntPtr[0]; }
            buffers = new StringBuilder[layouts.Length];
            for (int i = 0; i < buffers.Length; i++) buffers[i] = new StringBuilder();
        }

        void ClearBuffers()
        {
            foreach (var b in buffers) b.Length = 0;
        }

        void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            // Switching to/from the secure desktop (Ctrl+Alt+Del) swallows key-ups we would otherwise see.
            Array.Clear(down, 0, down.Length);
            ClearBuffers();
        }

        bool CtrlDown { get { return down[0xA2] || down[0xA3] || down[0x11]; } }
        bool AltDown { get { return down[0xA4] || down[0xA5] || down[0x12]; } }
        bool ShiftDown { get { return down[0xA0] || down[0xA1] || down[0x10]; } }
        bool WinDown { get { return down[0x5B] || down[0x5C]; } }

        uint CurrentMods()
        {
            uint m = 0;
            if (AltDown) m |= Native.MOD_ALT;
            if (CtrlDown) m |= Native.MOD_CONTROL;
            if (ShiftDown) m |= Native.MOD_SHIFT;
            if (WinDown) m |= Native.MOD_WIN;
            return m;
        }

        public static bool IsModifierVk(int vk)
        {
            switch (vk)
            {
                case 0x10: case 0x11: case 0x12:
                case 0xA0: case 0xA1: case 0xA2: case 0xA3: case 0xA4: case 0xA5:
                case 0x5B: case 0x5C:
                    return true;
            }
            return false;
        }

        IntPtr KbProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                int mode = kbMode;
                if (nCode < 0 || mode == KbOff) return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);

                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                int msg = (int)wParam;
                int vk = (int)(k.vkCode & 0xFF);
                bool isDown = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;

                if (isDown)
                {
                    bool repeat = down[vk];
                    down[vk] = true;

                    if (!repeat && comboVk != 0 && vk == comboVk && CurrentMods() == comboMods)
                    {
                        blockedDown[vk] = true;
                        Raise("combo");
                        return (IntPtr)1;
                    }
                    if (mode == KbWatch) return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);

                    blockedDown[vk] = true;
                    if (!IsModifierVk(vk)) HandleTyping(vk, k.scanCode);
                    return (IntPtr)1;
                }
                else
                {
                    down[vk] = false;
                    // A key-up is only blocked if we blocked its key-down. Keys held when the lock started
                    // (e.g. the Ctrl+Alt of the lock shortcut) are released normally, so nothing gets stuck.
                    if (blockedDown[vk])
                    {
                        blockedDown[vk] = false;
                        return (IntPtr)1;
                    }
                    return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                }
            }
            catch
            {
                return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
            }
        }

        void HandleTyping(int vk, uint scan)
        {
            if (vk == 0x0D) { SubmitPassword(); return; }          // Enter
            if (vk == 0x1B) { ClearBuffers(); return; }               // Esc
            if (vk == 0x08)                                          // Backspace
            {
                foreach (var b in buffers) if (b.Length > 0) b.Length--;
                return;
            }
            bool ctrl = CtrlDown, alt = AltDown;
            if (WinDown || (ctrl != alt)) return; // shortcuts are not characters; Ctrl+Alt = AltGr is allowed

            var st = new byte[256];
            if (ShiftDown) { st[0x10] = 0x80; st[0xA0] = 0x80; }
            if ((Native.GetKeyState(0x14) & 1) != 0) st[0x14] = 0x01;
            if (ctrl && alt) { st[0x11] = 0x80; st[0x12] = 0x80; st[0xA2] = 0x80; st[0xA5] = 0x80; }

            // Type into one buffer per installed keyboard layout, so the password matches no matter
            // which layout is active.
            var buf = new char[8];
            for (int i = 0; i < layouts.Length; i++)
            {
                int r = Native.ToUnicodeEx((uint)vk, scan, st, buf, buf.Length, 0x4 /* don't change kernel state */, layouts[i]);
                if (r <= 0) continue;
                for (int c = 0; c < r && c < buf.Length; c++)
                {
                    if (buf[c] < 0x20) continue;
                    if (buffers[i].Length < MaxTyped) buffers[i].Append(buf[c]);
                }
            }
        }

        void SubmitPassword()
        {
            string[] candidates = buffers.Select(b => b.ToString()).Where(s => s.Length > 0).Distinct().ToArray();
            ClearBuffers();
            if (candidates.Length == 0) return;
            if (Interlocked.CompareExchange(ref verifying, 1, 0) != 0) return;
            var verifier = Verifier;
            // Hashing takes ~100 ms, far too slow for a hook callback, so it runs on the thread pool.
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                try
                {
                    if (verifier != null)
                        foreach (var c in candidates)
                            if (verifier(c)) { ok = true; break; }
                }
                catch { }
                finally { Interlocked.Exchange(ref verifying, 0); }
                if (ok) Raise("password");
                else
                {
                    var w = WrongPassword;
                    if (w != null) w();
                }
            });
        }

        void Raise(string reason)
        {
            var h = UnlockRequested;
            if (h != null) h(reason);
        }

        IntPtr MsProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode < 0 || !msBlock) return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                int msg = (int)wParam;
                int bit = 0;
                bool isDown = false, isUp = false;
                switch (msg)
                {
                    case Native.WM_LBUTTONDOWN: bit = 1; isDown = true; break;
                    case Native.WM_LBUTTONUP: bit = 1; isUp = true; break;
                    case Native.WM_RBUTTONDOWN: bit = 2; isDown = true; break;
                    case Native.WM_RBUTTONUP: bit = 2; isUp = true; break;
                    case Native.WM_MBUTTONDOWN: bit = 4; isDown = true; break;
                    case Native.WM_MBUTTONUP: bit = 4; isUp = true; break;
                    case Native.WM_XBUTTONDOWN:
                    case Native.WM_XBUTTONUP:
                        var s = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        bit = ((s.mouseData >> 16) & 0xFFFF) == 1 ? 8 : 16;
                        if (msg == Native.WM_XBUTTONDOWN) isDown = true; else isUp = true;
                        break;
                }
                if (isUp)
                {
                    if ((blockedButtons & bit) != 0)
                    {
                        blockedButtons &= ~bit;
                        return (IntPtr)1;
                    }
                    return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                }
                if (isDown) blockedButtons |= bit;
                return (IntPtr)1; // moves, wheel and button presses
            }
            catch
            {
                return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
            }
        }
    }
}
