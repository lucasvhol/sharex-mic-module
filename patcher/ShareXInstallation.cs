using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ShareXMic.Deployment;

namespace ShareXMic.Patcher;

internal static class ShareXInstallation
{
    internal static string Resolve(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            string directory = Preferences.Normalize(path);
            if (File.Exists(directory) && Path.GetFileName(directory).Equals("ShareX.exe", StringComparison.OrdinalIgnoreCase))
                directory = Path.GetDirectoryName(directory);
            if (!File.Exists(Path.Combine(directory, "ShareX.exe")))
                throw new FileNotFoundException($"ShareX.exe was not found in {directory}.");
            return directory;
        }

        string[] running = RunningPaths().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (running.Length > 1)
            throw new InvalidOperationException("More than one ShareX installation is running. Select one with -ShareXPath.");
        if (running.Length == 1) return running[0];

        var candidates = RegisteredPaths().Concat(new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ShareX"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ShareX"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ShareX"),
            Path.Combine(AppContext.BaseDirectory, "ShareX"),
            AppContext.BaseDirectory
        }).Where(path => !string.IsNullOrWhiteSpace(path))
          .Select(path => Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')))
          .Where(path => Path.IsPathFullyQualified(path) && File.Exists(Path.Combine(path, "ShareX.exe")))
          .Select(Preferences.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        if (candidates.Length == 1) return candidates[0];
        throw new InvalidOperationException(candidates.Length == 0
            ? "ShareX was not detected. Select the installation directory with -ShareXPath."
            : $"More than one ShareX installation was found. Use -ShareXPath. {string.Join(" | ", candidates)}");
    }

    private static IEnumerable<string> RegisteredPaths()
    {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var app = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\ShareX.exe");
                if (app?.GetValue(null) is string exe)
                    yield return Path.GetDirectoryName(exe.Trim('"'));

                using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;
                foreach (string name in uninstall.GetSubKeyNames())
                {
                    using var item = uninstall.OpenSubKey(name);
                    if (item?.GetValue("DisplayName") is not string display ||
                        !(display.Equals("ShareX", StringComparison.OrdinalIgnoreCase) ||
                          display.StartsWith("ShareX ", StringComparison.OrdinalIgnoreCase))) continue;
                    if (item.GetValue("InstallLocation") is string path) yield return path;
                    if (item.GetValue("DisplayIcon") is string icon)
                        yield return Path.GetDirectoryName(icon.Split(',')[0].Trim().Trim('"'));
                }
            }
        }
    }

    private static IEnumerable<string> RunningPaths()
    {
        foreach (Process process in Process.GetProcessesByName("ShareX"))
        {
            using (process)
            {
                string path = ProcessDirectory(process, false);
                if (path != null) yield return path;
            }
        }
    }

    private static string ProcessDirectory(Process process, bool requireAccess)
    {
        try { return Path.GetDirectoryName(process.MainModule?.FileName); }
        catch (InvalidOperationException) when (process.HasExited) { return null; }
        catch (Win32Exception) when (process.HasExited || !requireAccess) { return null; }
    }

    internal static void Stop(string directory, Action<string[]> onStopped)
    {
        using var self = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName("ShareX");
        try
        {
            foreach (Process process in processes)
            {
                if (!string.Equals(ProcessDirectory(process, true), directory, StringComparison.OrdinalIgnoreCase)) continue;
                if (process.SessionId != self.SessionId)
                    throw new InvalidOperationException($"ShareX (PID {process.Id}) is running in another Windows session.");
                if (process.HasExited) continue;
                string[] restart = RestartArguments(process.Id);
                bool requested = HostWindows.CloseShareXHost((uint)process.Id) || process.CloseMainWindow();
                if (!requested || !process.WaitForExit(10000))
                    throw new InvalidOperationException($"ShareX (PID {process.Id}) did not close. Exit it from its tray menu, then retry.");
                onStopped(restart);
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    internal static void RequireStopped(string directory)
    {
        var processes = Process.GetProcessesByName("ShareX");
        try
        {
            if (processes.Any(process => string.Equals(ProcessDirectory(process, true), directory, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("ShareX restarted during the operation. Exit it and try again.");
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    internal static void Restart(string directory, string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(directory, "ShareX.exe"))
        {
            WorkingDirectory = directory,
            UseShellExecute = false
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start);
    }

    private static string[] RestartArguments(int pid)
    {
        // Carry profile and instance flags through restart without replaying capture or upload actions.
        var result = new List<string> { "-silent" };
        string command = ReadCommandLine(pid);
        IntPtr args = CommandLineToArgvW(command, out int count);
        if (args == IntPtr.Zero) throw new Win32Exception();
        try
        {
            for (int index = 1; index < count; index++)
            {
                string arg = Marshal.PtrToStringUni(Marshal.ReadIntPtr(args, index * IntPtr.Size));
                if (arg == null || !arg.StartsWith('-')) continue;
                string flag = arg.TrimStart('-').ToUpperInvariant() switch
                {
                    "PORTABLE" or "P" => "-portable", "MULTI" or "M" => "-multi",
                    "SANDBOX" => "-sandbox", "NOHOTKEYS" => "-NoHotkeys", _ => null
                };
                if (flag != null && !result.Contains(flag)) result.Add(flag);
            }
        }
        finally { LocalFree(args); }
        return result.ToArray();
    }

    private static string ReadCommandLine(int pid)
    {
        object locator = null, services = null, instance = null;
        try
        {
            locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true));
            services = ((dynamic)locator).ConnectServer(".", @"root\cimv2");
            instance = ((dynamic)services).Get($"Win32_Process.Handle='{pid}'");
            return (string)((dynamic)instance).CommandLine ??
                throw new InvalidOperationException($"The command line for ShareX (PID {pid}) is unavailable. Exit ShareX before patching.");
        }
        finally
        {
            if (instance != null) Marshal.FinalReleaseComObject(instance);
            if (services != null) Marshal.FinalReleaseComObject(services);
            if (locator != null) Marshal.FinalReleaseComObject(locator);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int argumentCount);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
