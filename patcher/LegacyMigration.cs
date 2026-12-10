using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ShareXMic.Deployment;

namespace ShareXMic.Patcher;

internal sealed class LegacyMigration(string directory, string settings, string legacy, string programs, string startup)
{
    internal LegacyMigration(string directory) : this(directory, Preferences.DirectoryFor(directory),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShareXMicPhase0"),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.Startup)) { }

    private string Journal => Path.Combine(settings, "legacy-migration.json");

    private sealed record Entry(string Path, byte[] Contents);
    private sealed record Plan(Entry[] Preferences, Entry[] Shortcuts);

    internal bool Run()
    {
        string source = Path.Combine(legacy, "settings.json");
        if (!File.Exists(source) && !File.Exists(Journal)) return false;

        Directory.CreateDirectory(settings);
        using var handle = new FileStream(Path.Combine(settings, "migration.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        if (File.Exists(Journal))
        {
            Plan previous = JsonSerializer.Deserialize<Plan>(PatchFiles.Read(Journal)) ??
                throw new InvalidDataException("The Phase 0 migration journal is invalid.");
            Rollback(previous);
        }

        if (!File.Exists(source)) return false;
        var marker = JsonNode.Parse(File.ReadAllText(source));
        string host = marker?["ShareXDirectory"]?.GetValue<string>();
        if (string.IsNullOrEmpty(host) ||
            !string.Equals(Preferences.Normalize(host), directory, StringComparison.OrdinalIgnoreCase)) return false;

        var preferences = Preferences.Read(source);
        preferences.Resolve();
        var newFiles = new List<Entry>();
        AddIfMissing(newFiles, "settings.json", JsonSerializer.SerializeToUtf8Bytes(preferences, Preferences.JsonOptions));
        if (File.Exists(source + ".feedback"))
        {
            Preferences.FeedbackName(File.ReadAllText(source + ".feedback"));
            AddIfMissing(newFiles, "settings.json.feedback", PatchFiles.Read(source + ".feedback"));
        }
        if (File.Exists(source + ".hotkeys"))
            AddIfMissing(newFiles, "settings.json.hotkeys", PatchFiles.Read(source + ".hotkeys"));

        var links = new List<Entry>();
        FindShortcut(links, programs, false);
        FindShortcut(links, startup, true);
        if (newFiles.Count == 0 && links.Count == 0) return false;

        var plan = new Plan(newFiles.ToArray(), links.ToArray());
        PatchFiles.AtomicWrite(Journal, JsonSerializer.SerializeToUtf8Bytes(plan, Preferences.JsonOptions));
        try
        {
            foreach (Entry file in plan.Preferences)
            {
                if (File.Exists(file.Path)) throw new IOException($"A microphone preference appeared during migration. {file.Path}");
                PatchFiles.AtomicWrite(file.Path, file.Contents);
            }
            foreach (Entry link in plan.Shortcuts)
            {
                if (!PatchFiles.Read(link.Path).AsSpan().SequenceEqual(link.Contents))
                    throw new IOException($"The Phase 0 shortcut changed during migration. {link.Path}");
                File.Delete(link.Path);
            }
            File.Delete(Journal);
            return true;
        }
        catch
        {
            Rollback(plan);
            throw;
        }
    }

    private void AddIfMissing(List<Entry> files, string name, byte[] bytes)
    {
        string file = Path.Combine(settings, name);
        if (!File.Exists(file)) files.Add(new Entry(file, bytes));
    }

    private void FindShortcut(List<Entry> links, string folder, bool signIn)
    {
        string launcher = Path.Combine(legacy, "Launch.ps1");
        if (!File.Exists(launcher) || !File.Exists(Path.Combine(legacy, "ShareXMic.dll"))) return;
        string path = Shortcut(folder);
        if (!File.Exists(path)) return;
        byte[] bytes = PatchFiles.Read(path);
        object shell = null;
        object link = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true));
            link = ((dynamic)shell).CreateShortcut(path);
            dynamic shortcut = link;
            string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string arguments = $"-NoProfile -WindowStyle Hidden -File \"{launcher}\"" + (signIn ? " -SignIn" : "");
            if (string.Equals((string)shortcut.TargetPath, powershell, StringComparison.OrdinalIgnoreCase) &&
                string.Equals((string)shortcut.WorkingDirectory, legacy, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(((string)shortcut.Arguments).Trim(), arguments, StringComparison.OrdinalIgnoreCase))
                links.Add(new Entry(path, bytes));
        }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }

    private static string Shortcut(string folder) => Path.Combine(folder, "ShareX Microphone.lnk");

    private void Rollback(Plan plan)
    {
        foreach (Entry link in plan.Shortcuts)
        {
            if (link.Path != Shortcut(programs) && link.Path != Shortcut(startup))
                throw new InvalidDataException("The migration journal contains an invalid shortcut path.");
            if (!File.Exists(link.Path)) PatchFiles.AtomicWrite(link.Path, link.Contents);
        }
        foreach (Entry file in plan.Preferences)
        {
            string name = Path.GetFileName(file.Path);
            if (file.Path != Path.Combine(settings, name) || name is not ("settings.json" or "settings.json.feedback" or "settings.json.hotkeys"))
                throw new InvalidDataException("The migration journal contains an invalid preference path.");
            if (File.Exists(file.Path) && PatchFiles.Read(file.Path).AsSpan().SequenceEqual(file.Contents))
                File.Delete(file.Path);
        }
        File.Delete(Journal);
    }
}
