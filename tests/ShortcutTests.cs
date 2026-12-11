using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using ShareXMic;

internal static class ShortcutTests
{
    private static void Expect(ChordState chord, int key, bool up, bool suppress, bool toggle)
    {
        bool activated;
        bool consumed = chord.Handle(key, up, out activated);
        if (consumed != suppress || activated != toggle)
            throw new Exception(string.Format("Unexpected result for VK {0:X2}, up={1}.", key, up));
    }

    private static void TestReservedWindowsChord()
    {
        const int winAlt = 9;
        const int k = 0x4B;
        bool reserved = RegisterHotKey(IntPtr.Zero, 1, winAlt, k);
        if (!reserved && Marshal.GetLastWin32Error() != 1409)
            throw new Win32Exception();

        try
        {
            using var hotkey = new Hotkey(k, winAlt, false, _ => { });
        }
        finally
        {
            if (reserved) UnregisterHotKey(IntPtr.Zero, 1);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [STAThread]
    private static void Main()
    {
        const int k = 0x4B;
        const int leftWin = 0x5B;
        const int rightWin = 0x5C;
        const int leftAlt = 0xA4;
        const int rightAlt = 0xA5;
        const int shift = 0xA0;
        var chord = new ChordState(k, 9, key => false);
        Expect(chord, k, false, false, false);
        Expect(chord, leftWin, false, false, false);
        Expect(chord, leftAlt, false, false, false);
        Expect(chord, k, false, false, false); // Auto-repeat of an unrelated press.
        Expect(chord, k, true, false, false);
        Expect(chord, shift, false, false, false);
        Expect(chord, k, false, false, false); // Extra modifier.
        Expect(chord, k, true, false, false);
        Expect(chord, shift, true, false, false);
        Expect(chord, 0x41, false, false, false); // Unrelated key passes through.
        Expect(chord, k, false, true, true);
        Expect(chord, k, false, true, false);
        Expect(chord, leftWin, true, false, false);
        Expect(chord, k, false, true, false);
        Expect(chord, k, true, true, false);
        Expect(chord, rightWin, false, false, false);
        Expect(chord, rightAlt, false, false, false);
        Expect(chord, leftAlt, true, false, false);
        Expect(chord, k, false, true, true);
        Expect(chord, k, true, true, false);

        var heldAtInstall = new ChordState(k, 9, key => key == k || key == leftWin || key == leftAlt);
        Expect(heldAtInstall, k, false, false, false);
        Expect(heldAtInstall, k, true, false, false);
        Expect(heldAtInstall, k, false, true, true);
        TestReservedWindowsChord();
        Console.WriteLine("Shortcut state and reserved hotkey tests passed.");
    }
}
