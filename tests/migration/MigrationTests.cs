using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using ShareXMic.Deployment;
using ShareXMic.Patcher;

internal static class MigrationTests
{
    [STAThread]
    private static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), $"ShareX-Mic-Migration-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try { Verify(root); }
        finally { Directory.Delete(root, true); }
    }

    private static void Verify(string root)
    {
        string directory = Create("ShareX");
        string settings = Create("new-settings");
        string legacy = Create("ShareXMicPhase0");
        string programs = Create("Programs");
        string startup = Create("Startup");
        string launcher = Path.Combine(legacy, "Launch.ps1");
        File.WriteAllText(launcher, "");
        File.WriteAllText(Path.Combine(legacy, "ShareXMic.dll"), "");
        string source = Path.Combine(legacy, "settings.json");
        File.WriteAllText(source, JsonSerializer.Serialize(new
        {
            ShareXDirectory = directory, Shortcut = "Ctrl+Shift+F11", Role = "Multimedia",
            Route = "Hook", Sound = true, Feedback = true
        }));
        File.WriteAllText(source + ".feedback", "Detailed");
        File.WriteAllText(source + ".hotkeys", "6,121");
        string menu = Path.Combine(programs, "ShareX Microphone.lnk");
        string signIn = Path.Combine(startup, "ShareX Microphone.lnk");
        NewLink(menu, "");
        NewLink(signIn, " -SignIn");
        string unrelated = Path.Combine(startup, "ShareX.lnk");
        NewLink(unrelated, " -SignIn");

        byte[] before = File.ReadAllBytes(menu);
        var migration = new LegacyMigration(directory, settings, legacy, programs, startup);
        using (File.Open(signIn, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                migration.Run();
                throw new InvalidOperationException("Expected shortcut removal to fail.");
            }
            catch (IOException) { }
        }
        Require(File.ReadAllBytes(menu).AsSpan().SequenceEqual(before), "Removed shortcut was not recovered.");
        Require(File.Exists(signIn), "Locked sign-in shortcut was removed.");
        Require(!File.Exists(Path.Combine(settings, "settings.json")), "Preferences survived a failed migration.");

        // A link in the reserved location with a different target belongs to another application.
        NewLink(signIn, " -NoExit");
        byte[] unrelatedSignIn = File.ReadAllBytes(signIn);
        Require(migration.Run(), "Migration did not run.");
        Require(!File.Exists(menu), "Verified Phase 0 menu shortcut survived.");
        Require(File.ReadAllBytes(signIn).AsSpan().SequenceEqual(unrelatedSignIn), "Unrelated same-name shortcut changed.");
        Require(File.Exists(unrelated), "Unrelated ShareX startup shortcut changed.");
        string migrated = Path.Combine(settings, "settings.json");
        var preferences = Preferences.Read(migrated);
        Require(preferences.Resolve() == new ShortcutSettings(6, 122, 1, true, true, "Compact"),
            "Legacy shortcut, role, route, sound or feedback did not migrate.");
        Require(File.ReadAllText(migrated + ".feedback") == "Detailed", "Feedback override did not migrate.");
        Require(File.ReadAllText(migrated + ".hotkeys") == "6,121", "Edited shortcuts did not migrate.");
        Require(File.Exists(source), "The original Phase 0 settings were removed.");
        File.WriteAllText(migrated + ".feedback", "Off");
        Require(!migration.Run(), "Migration reran with existing settings and no owned links.");
        Require(File.ReadAllText(migrated + ".feedback") == "Off", "Reapply rolled back a new preference.");
        Console.WriteLine("Phase 0 migration, rollback, and shortcut ownership tests passed.");

        string Create(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        void NewLink(string path, string arguments)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            object link = null;
            try
            {
                link = ((dynamic)shell).CreateShortcut(path);
                dynamic shortcut = link;
                shortcut.TargetPath = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                shortcut.WorkingDirectory = legacy;
                shortcut.Arguments = $"-NoProfile -WindowStyle Hidden -File \"{launcher}\"{arguments}";
                shortcut.Save();
            }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
