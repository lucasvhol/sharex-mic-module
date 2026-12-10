using System;
using System.Runtime.InteropServices;
using System.Text;

public static class HostWindows
{
    public static bool CloseShareXHost(uint processId)
    {
        IntPtr window = Find(processId);
        return window != IntPtr.Zero && PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
    }

    private static IntPtr Find(uint processId)
    {
        IntPtr result = IntPtr.Zero;
        EnumWindows(delegate(IntPtr window, IntPtr context)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != processId) return true;
            var title = new StringBuilder(80);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() != "ShareX - Hotkey host") return true;
            result = window;
            return false;
        }, IntPtr.Zero);
        return result;
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr context);
    [DllImport("user32")]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr context);
    [DllImport("user32")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);
    [DllImport("user32", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
