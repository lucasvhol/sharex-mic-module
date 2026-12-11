using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ShareXMic
{
    internal sealed class ChordState
    {
        private static readonly int[] modifierKeys = { 0xA4, 0xA5, 0xA2, 0xA3, 0xA0, 0xA1, 0x5B, 0x5C };
        private readonly int key;
        private readonly int modifiers;
        private int physicalModifiers;
        private bool held;
        private bool consumed;

        internal ChordState(int key, int modifiers, Func<int, bool> isDown)
        {
            this.key = key;
            this.modifiers = modifiers;
            held = isDown(key);
            for (int i = 0; i < modifierKeys.Length; i++)
                if (isDown(modifierKeys[i])) physicalModifiers |= 1 << i;
        }

        internal bool Handle(int virtualKey, bool up, out bool activate)
        {
            activate = false;
            if (virtualKey != key)
            {
                int index = Array.IndexOf(modifierKeys, virtualKey);
                if (index >= 0)
                {
                    int mask = 1 << index;
                    physicalModifiers = up ? physicalModifiers & ~mask : physicalModifiers | mask;
                }
                return false;
            }

            if (up)
            {
                bool suppress = consumed;
                held = consumed = false;
                return suppress;
            }
            if (held) return consumed;

            held = true;
            int effective = 0;
            for (int i = 0; i < 4; i++)
                if ((physicalModifiers & (3 << (i * 2))) != 0) effective |= 1 << i;
            activate = consumed = effective == modifiers;
            return consumed;
        }
    }

    internal sealed class Hotkey : NativeWindow, IDisposable
    {
        private const int HotkeyId = 1;
        private const int HotkeyMessage = 0x0312;
        private const int HookMessage = 0x8000 + 12;
        private const int WinModifier = 0x0008;
        private const int NoRepeat = 0x4000;
        private const int HotkeyAlreadyRegistered = 1409;
        private const int LowLevelKeyboard = 13;
        private readonly Action<long> receive;
        private readonly ChordState chord;
        private readonly HookProcedure callback;
        private IntPtr hook;
        private bool registered;

        internal Hotkey(int key, int modifiers, bool intercept, Action<long> receive)
        {
            this.receive = receive;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            try
            {
                if (!intercept)
                {
                    registered = RegisterHotKey(Handle, HotkeyId, modifiers | NoRepeat, key);
                    if (registered) return;

                    int error = Marshal.GetLastWin32Error();
                    if (error != HotkeyAlreadyRegistered || (modifiers & WinModifier) == 0)
                        throw new Win32Exception(error);
                }

                chord = new ChordState(key, modifiers, k => GetAsyncKeyState(k) < 0);
                callback = OnKeyboard;
                hook = SetWindowsHookEx(LowLevelKeyboard, callback, GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) throw new Win32Exception();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
        {
            if (code != 0 || (Marshal.ReadInt32(data, 8) & 0x10) != 0) // HC_ACTION and LLKHF_INJECTED
                return CallNextHookEx(IntPtr.Zero, code, message, data);

            bool activate;
            bool up = (Marshal.ReadInt32(data, 8) & 0x80) != 0; // LLKHF_UP
            if (chord.Handle(Marshal.ReadInt32(data), up, out activate))
            {
                if (activate) PostMessage(Handle, HookMessage, IntPtr.Zero, IntPtr.Zero);
                return new IntPtr(1);
            }
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        protected override void WndProc(ref Message message)
        {
            if ((registered && message.Msg == HotkeyMessage && message.WParam == new IntPtr(HotkeyId)) ||
                (hook != IntPtr.Zero && message.Msg == HookMessage))
            {
                receive(Stopwatch.GetTimestamp());
                return;
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            if (registered)
            {
                UnregisterHotKey(Handle, HotkeyId);
                registered = false;
            }
            if (Handle != IntPtr.Zero) DestroyHandle();
        }

        private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

        [DllImport("user32", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int kind, HookProcedure callback, IntPtr module, uint thread);
        [DllImport("user32")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32", EntryPoint = "PostMessageW")]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string moduleName);
    }
}
