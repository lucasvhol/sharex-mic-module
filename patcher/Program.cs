using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;
using ShareXMic.Deployment;

namespace ShareXMic.Patcher;

internal static class Program
{
    internal enum Operation { Apply, Restore, Check }
    internal record Result(string Message, int ExitCode);
    private static string LogPath => Path.Combine(Preferences.Root, "patcher.log");

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Operation operation = Operation.Apply;
            string path = null;
            bool explicitOperation = false, gui = false, worker = false;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToUpperInvariant())
                {
                    case "-CHECK":
                    case "-RESTORE":
                        if (explicitOperation) throw new ArgumentException("Choose one operation.");
                        explicitOperation = true;
                        operation = args[i].Equals("-Check", StringComparison.OrdinalIgnoreCase) ? Operation.Check : Operation.Restore;
                        break;
                    case "-SHAREXPATH":
                        if (path != null || ++i >= args.Length) throw new ArgumentException("Specify one ShareX installation directory.");
                        path = args[i];
                        break;
                    case "-GUI": gui = true; break;
                    case "--INSTALLATION-WRITER": worker = true; break;
                    case "-HELP":
                    case "--HELP":
                    case "-?":
                        Console.WriteLine("ShareX.MicPatcher.exe [-Check | -Restore | -Gui] [-ShareXPath <directory>]");
                        return 0;
                    default: throw new ArgumentException($"Unknown argument {args[i]}.");
                }
            }

            if (worker)
            {
                using var identity = WindowsIdentity.GetCurrent();
                if (gui || operation == Operation.Check || string.IsNullOrWhiteSpace(path) ||
                    !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("The installation writer requires an elevated patch operation and an explicit path.");
                string directory = ShareXInstallation.Resolve(path);
                ShareXInstallation.RequireStopped(directory);
                new PatchFiles(directory).Change(operation == Operation.Restore);
                Log($"Installation writer completed {operation} for {directory}.");
                return 0;
            }

            if (gui)
            {
                if (explicitOperation) throw new ArgumentException("Choose the operation inside the graphical interface.");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var form = new PatcherForm(path);
                Application.Run(form);
                return form.ExitCode;
            }

            Result result = Run(operation, path);
            if (result.ExitCode == 2) Console.Error.WriteLine(result.Message);
            else Console.WriteLine(result.Message);
            return result.ExitCode;
        }
        catch (Exception exception)
        {
            Result result = Failure(exception);
            Console.Error.WriteLine(result.Message);
            return result.ExitCode;
        }
    }

    internal static Result Run(Operation operation, string path)
    {
        try
        {
            string directory = ShareXInstallation.Resolve(path);
            var files = new PatchFiles(directory);
            Log($"{operation} {directory}");
            bool restore = operation == Operation.Restore;
            var status = files.Inspect(restore);
            if (operation == Operation.Check)
            {
                Log(status.Description);
                string location = $"Installation  {directory}{Environment.NewLine}Preferences  {Preferences.DirectoryFor(directory)}";
                return new Result(status.Description + Environment.NewLine + location, status.ExitCode);
            }

            var restarts = new List<string[]>();
            bool changed = false;
            try
            {
                if (status.NeedsWrite)
                {
                    bool elevate = !files.CanWrite();
                    ShareXInstallation.Stop(directory, restarts.Add);
                    WriteInstallation(directory, files, restore, elevate);
                    changed = true;
                }

                var final = files.Inspect(restore);
                if (restore && final.ExitCode != 1 || !restore && final.ExitCode != 0)
                    throw new IOException($"The installation did not pass verification. {final.Description}");

                if (!restore)
                {
                    try
                    {
                        if (new LegacyMigration(directory).Run()) Log("Phase 0 settings and shortcut migration completed.");
                    }
                    catch (Exception exception)
                    {
                        if (changed && status.ExitCode == 1) WriteInstallation(directory, files, true, !files.CanWrite());
                        throw new IOException("Phase 0 migration could not complete. " + exception.Message, exception);
                    }
                }

                string message = restore ? "The microphone hook is absent. ShareX can open normally." : final.Description;
                Log(message);
                return new Result(message, 0);
            }
            finally
            {
                foreach (string[] arguments in restarts)
                {
                    ShareXInstallation.Restart(directory, arguments);
                    Log($"Reopened {directory}.");
                }
            }
        }
        catch (Exception exception) { return Failure(exception); }
    }

    private static void WriteInstallation(string directory, PatchFiles files, bool restore, bool elevate)
    {
        ShareXInstallation.RequireStopped(directory);
        if (!elevate)
        {
            files.Change(restore);
            return;
        }

        var start = new ProcessStartInfo(Environment.ProcessPath)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("--installation-writer");
        if (restore) start.ArgumentList.Add("-Restore");
        start.ArgumentList.Add("-ShareXPath");
        start.ArgumentList.Add(directory);
        using var process = Process.Start(start) ?? throw new IOException("Could not start the elevated installation writer.");
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new IOException($"The elevated installation writer failed with exit code {process.ExitCode}. See {LogPath}.");
    }

    private static Result Failure(Exception exception)
    {
        Log(exception.ToString());
        string message = exception is Win32Exception { NativeErrorCode: 1223 }
            ? "Administrator authorization was canceled."
            : exception.Message;
        return new Result($"{message}{Environment.NewLine}Log file {LogPath}", 2);
    }

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Preferences.Root);
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512 * 1024) File.Delete(LogPath);
            File.AppendAllText(LogPath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
