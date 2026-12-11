using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ShareXMic;
using ShareXMic.Deployment;

internal static class StartupHook
{
    private static int initialized;

    public static void Initialize()
    {
        if (Interlocked.Exchange(ref initialized, 1) != 0) return;

        string trace = null;
        string log = null;
        long entered = Stopwatch.GetTimestamp();
        try
        {
            Assembly host = Assembly.GetEntryAssembly();
            string directory = AppContext.BaseDirectory;
            string exe = Environment.ProcessPath;
            if (host?.GetName().Name != "ShareX" || exe == null ||
                !string.Equals(exe, Path.Combine(directory, "ShareX.exe"), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(host.Location, Path.Combine(directory, "ShareX.dll"), StringComparison.OrdinalIgnoreCase))
                return;

            string config = Preferences.DirectoryFor(directory);
            log = Path.Combine(config, "module.log");
            if (File.Exists(Path.Combine(config, "trace.enabled"))) trace = Path.Combine(config, "trace.csv");
            string path = Path.Combine(config, "settings.json");
            string feedback = path + ".feedback";
            if (host.GetName().Version?.ToString(3) != HostCompatibility.Release ||
                Environment.Version.ToString(3) != HostCompatibility.RuntimeVersion)
                throw new InvalidOperationException("This ShareX version or bundled runtime is unsupported.");
            HostCompatibility.Check(directory, false);
            ShortcutSettings options = ReadOptions(path, feedback, log);
            bool interactive = !Environment.GetCommandLineArgs().Contains("-silent", StringComparer.OrdinalIgnoreCase);

            ShareXBridge.Trace(trace, "loaded", Environment.Version.ToString());
            new ShareXBridge(host, options, trace, feedback, log, entered, interactive).WaitForShareX();
        }
        catch (Exception exception)
        {
            Report(log, trace, "startup_error", exception);
        }
    }

    private static ShortcutSettings ReadOptions(string path, string feedback, string log)
    {
        Preferences settings = new();
        if (File.Exists(path))
        {
            try
            {
                var saved = Preferences.Read(path);
                saved.Resolve();
                settings = saved;
            }
            catch (Exception exception) { Report(log, null, "settings_error", exception); }
        }
        string startupNotification = Path.ChangeExtension(feedback, "startup");
        if (File.Exists(startupNotification))
        {
            try { settings = settings with { StartupNotification = bool.Parse(File.ReadAllText(startupNotification)) }; }
            catch (Exception exception) { Report(log, null, "settings_error", exception); }
        }
        if (File.Exists(feedback))
        {
            try { return settings.Resolve(File.ReadAllText(feedback)); }
            catch (Exception exception) { Report(log, null, "settings_error", exception); }
        }
        return settings.Resolve();
    }

    internal static void Report(string log, string trace, string stage, Exception exception)
    {
        string message = exception.GetBaseException().Message;
        ShareXBridge.Trace(trace, stage, message);
        if (log == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(log));
            if (File.Exists(log) && new FileInfo(log).Length > 128 * 1024) File.Delete(log);
            ShareXBridge.Trace(log, stage, message);
        }
        catch (Exception) { }
    }
}

namespace ShareXMic
{
    internal sealed class ShareXBridge
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance;

        private readonly Assembly shareX;
        private readonly string trace;
        private readonly string log;
        private readonly int key;
        private readonly int modifiers;
        private readonly CaptureRole role;
        private readonly bool intercept;
        private readonly bool sound;
        private readonly string feedbackPath;
        private FeedbackMode feedback;
        private readonly bool interactive;
        private bool startupNotification;
        private bool starting = true;
        private readonly Queue<Request> pending = new Queue<Request>();
        private readonly long startup;

        private object dispatcher;
        private MethodInfo post;
        private object priority;
        private MethodInfo toast;
        private MethodInfo playSound;
        private object completedSound;
        private PropertyInfo hotkeyManager;
        private object lifetime;
        private EventInfo exit;
        private Delegate exitHandler;
        private Hotkey hotkey;
        private MicOverlay overlay;
        private MicrophoneTool microphoneTool;
        private ToolMenu toolMenu;
        private TrayStatus trayStatus;
        private HotkeyEditor hotkeyEditor;
        private object subscribedManager;
        private FieldInfo toggledField;
        private Delegate toggledHandler;
        private bool draining;
        private volatile bool disposed;

        private struct Request
        {
            internal long Received;
            internal Action<bool?, string> Status;
        }

        internal ShareXBridge(Assembly shareX, ShortcutSettings options, string trace, string feedbackPath, string log, long entered, bool interactive)
        {
            if (shareX == null || shareX.GetName().Name != "ShareX")
                throw new InvalidOperationException("The module requires the ShareX host.");
            this.shareX = shareX;
            this.trace = trace;
            this.log = log;
            startup = entered;
            this.feedbackPath = feedbackPath;
            modifiers = options.Modifiers;
            key = options.Key;
            role = (CaptureRole)options.Role;
            intercept = options.UseHook;
            sound = options.Sound;
            feedback = Enum.Parse<FeedbackMode>(options.Feedback);
            startupNotification = options.StartupNotification;
            this.interactive = interactive;
        }

        internal void WaitForShareX()
        {
            // ShareX signals this existing task once its settings and hotkey host are ready.
            Type router = shareX.GetType("ShareX.SingleInstanceCommandRouter", true);
            object signal = router.GetField("_ready", Members).GetValue(null);
            var ready = (Task)signal.GetType().GetProperty("Task").GetValue(signal, null);
            ready.ContinueWith(delegate
            {
                try
                {
                    Assembly avalonia = Assembly.Load("Avalonia.Base");
                    Type type = avalonia.GetType("Avalonia.Threading.Dispatcher", true);
                    dispatcher = type.GetProperty("UIThread", Members).GetValue(null, null);
                    Type priorityType = avalonia.GetType("Avalonia.Threading.DispatcherPriority", true);
                    priority = priorityType.GetField("Normal", Members).GetValue(null);
                    post = type.GetMethod("Post", new[] { typeof(Action), priorityType });
                    Post(Attach);
                }
                catch (Exception exception)
                {
                    StartupHook.Report(log, trace, "startup_error", exception);
                }
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }

        private void Post(Action action)
        {
            post.Invoke(dispatcher, new object[] { action, priority });
        }

        private void Attach()
        {
            try
            {
                Type app = Assembly.Load("Avalonia.Controls").GetType("Avalonia.Application", true);
                object current = app.GetProperty("Current").GetValue(null, null);
                lifetime = app.GetProperty("ApplicationLifetime").GetValue(current, null);
                exit = lifetime.GetType().GetEvent("Exit");
                exitHandler = Delegate.CreateDelegate(exit.EventHandlerType, this,
                    typeof(ShareXBridge).GetMethod("OnExit", Members));
                exit.AddEventHandler(lifetime, exitHandler);

                Type tasks = shareX.GetType("ShareX.TaskHelpers", true);
                toast = tasks.GetMethod("ShowNotificationTip", new[] { typeof(string), typeof(string), typeof(int) });
                if (sound)
                {
                    playSound = tasks.GetMethod("PlayNotificationSoundAsync", Members);
                    completedSound = Enum.Parse(playSound.GetParameters()[0].ParameterType, "ActionCompleted");
                }

                hotkeyManager = shareX.GetType("ShareX.ApplicationState", true).GetProperty("HotkeyManager", Members);
                AttachMenus();
                BindShortcut();
            }
            catch (Exception exception)
            {
                ShortcutError(exception);
                DisposeBinding();
            }
            finally { starting = false; }
        }

        private void AttachMenus()
        {
            try
            {
                toolMenu = new ToolMenu(shareX, OpenTool, MenuError);
            }
            catch (Exception exception) { MenuError(exception); }
            try
            {
                trayStatus = new TrayStatus(shareX, toolMenu, () => ReadStatus(ShowStatus), MenuError);
            }
            catch (Exception exception) { MenuError(exception); }
        }

        private void MenuError(Exception exception)
        {
            StartupHook.Report(log, trace, "menu_error", exception);
        }

        private void OpenTool()
        {
            try
            {
                if (microphoneTool == null)
                    microphoneTool = new MicrophoneTool(GetOverlay(), role, ReadStatus, () => feedback, SaveFeedback,
                        () => startupNotification, SaveStartupNotification,
                        exception => StartupHook.Report(log, trace, "settings_error", exception));
                microphoneTool.Open();
            }
            catch (Exception exception)
            {
                MenuError(exception);
                Notify("Could not open Microphone. " + exception.GetBaseException().Message);
            }
        }

        private MicOverlay GetOverlay()
        {
            if (overlay == null) overlay = new MicOverlay(shareX);
            return overlay;
        }

        private void SaveFeedback(FeedbackMode choice)
        {
            WritePreference(feedbackPath, choice.ToString());
            feedback = choice;
            if (overlay != null) overlay.Dispose();
        }

        private void SaveStartupNotification(bool enabled)
        {
            WritePreference(Path.ChangeExtension(feedbackPath, "startup"), enabled.ToString());
            startupNotification = enabled;
        }

        internal static void WritePreference(string path, string value)
        {
            if (!string.IsNullOrEmpty(path))
            {
                string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                    File.WriteAllText(staged, value);
                    File.Move(staged, path, true);
                }
                finally { if (File.Exists(staged)) File.Delete(staged); }
            }
        }

        private void BindShortcut()
        {
            try
            {
                hotkeyEditor = new HotkeyEditor(shareX, modifiers, key,
                    Path.ChangeExtension(feedbackPath, "hotkeys"), RegisterShortcut,
                    PostFeedback, OpenTool, ShortcutError);
            }
            catch (Exception exception)
            {
                Trace(trace, "editor_error", exception.GetBaseException().Message);
            }
            RefreshShortcuts();
            subscribedManager = hotkeyManager.GetValue(null, null);
            if (subscribedManager != null)
            {
                toggledField = subscribedManager.GetType().GetField("HotkeysToggledTrigger");
                toggledHandler = Delegate.CreateDelegate(toggledField.FieldType, this,
                    typeof(ShareXBridge).GetMethod("OnHotkeysToggled", Members));
                toggledField.SetValue(subscribedManager, Delegate.Combine((Delegate)toggledField.GetValue(subscribedManager),
                    toggledHandler));
            }
            Measure("ready", startup);
            string caption = hotkeyEditor == null ? (hotkey == null ? null : DefaultChord()) :
                hotkeyEditor.ActiveShortcut;
            if (startupNotification && interactive)
                ReadStatus((muted, error) =>
                {
                    try { GetOverlay().ShowStartup(muted, caption); }
                    catch (Exception exception) { StartupHook.Report(log, trace, "overlay_error", exception); }
                });
        }

        private void RefreshShortcuts()
        {
            if (disposed) return;
            if (hotkeyEditor != null) { hotkeyEditor.Bind(); return; }
            ReleaseShortcut();
            try { hotkey = RegisterShortcut(modifiers, key); }
            catch (Exception exception) { ShortcutError(exception); }
        }

        private void OnHotkeysToggled(bool enabled) { RefreshShortcuts(); }

        private void ShortcutError(Exception exception)
        {
            string message = exception.GetBaseException().Message;
            StartupHook.Report(log, trace, "binding_error", exception);
            if (!starting) Notify("Microphone shortcut unavailable. " + message);
        }

        private Hotkey RegisterShortcut(int chordModifiers, int chordKey)
        {
            Type state = shareX.GetType("ShareX.ApplicationState", true);
            object config = state.GetProperty("Settings", Members).GetValue(null, null);
            if ((bool)MicOverlay.Read(config, "DisableHotkeys")) return null;
            if (HasShareXAssignment(chordModifiers, chordKey))
                throw new InvalidOperationException("This shortcut is assigned in ShareX. Choose another in Hotkey settings.");
            return new Hotkey(chordKey, chordModifiers, intercept, received => OnHotkey(received, chordModifiers, chordKey));
        }

        private string DefaultChord()
        {
            var keys = new List<string>();
            if ((modifiers & 8) != 0) keys.Add("Win");
            if ((modifiers & 2) != 0) keys.Add("Ctrl");
            if ((modifiers & 4) != 0) keys.Add("Shift");
            if ((modifiers & 1) != 0) keys.Add("Alt");
            keys.Add(key >= 112 ? "F" + (key - 111).ToString(CultureInfo.InvariantCulture) :
                ((char)key).ToString());
            return string.Join(" + ", keys);
        }


        private bool HasShareXAssignment(int chordModifiers, int chordKey)
        {
            object manager = hotkeyManager.GetValue(null, null);
            if (manager == null) return false;
            var settings = (IEnumerable)manager.GetType().GetProperty("Hotkeys").GetValue(manager, null);
            foreach (object setting in settings)
            {
                object info = setting.GetType().GetProperty("HotkeyInfo").GetValue(setting, null);
                if (info == null) continue;
                Type type = info.GetType();
                if (Convert.ToInt32(type.GetProperty("KeyCode").GetValue(info, null)) == chordKey &&
                    Convert.ToInt32(type.GetProperty("ModifiersEnum").GetValue(info, null)) == chordModifiers)
                    return true;
            }
            return false;
        }

        private void OnHotkey(long received, int chordModifiers, int chordKey)
        {
            try { Accept(received, chordModifiers, chordKey); }
            catch (Exception exception)
            {
                Trace(trace, "dispatch_error", exception.GetBaseException().Message);
                Notify("Microphone shortcut unavailable. " + exception.GetBaseException().Message);
                ReleaseShortcut();
            }
        }

        private void Accept(long received, int chordModifiers, int chordKey)
        {
            if (disposed) return;
            object manager = hotkeyManager.GetValue(null, null);
            if (manager != null && (bool)MicOverlay.Read(manager, "IgnoreHotkeys")) return;
            if (HasShareXAssignment(chordModifiers, chordKey))
            {
                RefreshShortcuts();
                return;
            }

            Enqueue(new Request { Received = received });
        }

        private void ReadStatus(Action<bool?, string> completed)
        {
            Enqueue(new Request { Status = completed });
        }

        private void Enqueue(Request request)
        {
            lock (pending)
            {
                if (disposed) return;
                pending.Enqueue(request);
                if (draining) return;
                draining = true;
            }
            ThreadPool.QueueUserWorkItem(Drain);
        }

        private void Drain(object unused)
        {
            while (true)
            {
                Request request;
                lock (pending)
                {
                    if (disposed || pending.Count == 0)
                    {
                        draining = false;
                        return;
                    }
                    request = pending.Dequeue();
                }

                bool muted;
                try
                {
                    using (var endpoint = new Endpoint(role))
                        muted = request.Status == null ? endpoint.Toggle() : endpoint.Muted;
                    if (request.Status == null) Measure("toggle", request.Received);
                }
                catch (Exception exception)
                {
                    string error = exception.Message;
                    if (request.Status == null)
                    {
                        StartupHook.Report(log, trace, "toggle_error", exception);
                        PostFeedback(() => ShowFeedback(null, true, true));
                    }
                    else
                    {
                        StartupHook.Report(log, trace, "status_error", exception);
                        PostFeedback(() => request.Status(null, error));
                    }
                    continue;
                }

                if (request.Status == null)
                {
                    if (feedback != FeedbackMode.Off || sound || microphoneTool != null)
                        PostFeedback(() => ShowToggle(muted));
                }
                else PostFeedback(() => request.Status(muted, null));
            }
        }

        private void PostFeedback(Action action)
        {
            if (disposed) return;
            try
            {
                Post(() =>
                {
                    if (disposed) return;
                    try { action(); }
                    catch (Exception exception) { Trace(trace, "feedback_error", exception.GetBaseException().Message); }
                });
            }
            catch (Exception exception) { Trace(trace, "feedback_error", exception.GetBaseException().Message); }
        }

        private void ShowToggle(bool muted)
        {
            if (microphoneTool != null) microphoneTool.UpdateStatus(muted);
            if (feedback != FeedbackMode.Off) ShowFeedback(muted, feedback == FeedbackMode.Detailed, false);
            if (!sound || playSound == null) return;
            try { playSound.Invoke(null, new[] { completedSound, null }); }
            catch (Exception exception) { Trace(trace, "feedback_error", exception.GetBaseException().Message); }
        }

        private void ShowStatus(bool? muted, string error)
        {
            ShowFeedback(muted, true, true);
        }

        private void ShowFeedback(bool? muted, bool detailed, bool statusRequest)
        {
            try { GetOverlay().Show(muted, role, detailed, statusRequest); }
            catch (Exception exception)
            {
                Trace(trace, "overlay_error", exception.GetBaseException().Message);
                if (overlay != null) overlay.Dispose();
                Notify(MicOverlay.StatusText(muted));
            }
        }

        private void Notify(string message)
        {
            try
            {
                if (toast != null)
                    toast.Invoke(null, new object[] { message, "ShareX Microphone", -1 });
            }
            catch (Exception exception) { Trace(trace, "feedback_error", exception.GetBaseException().Message); }
        }

        private void OnExit(object sender, EventArgs args)
        {
            DisposeBinding();
            Trace(trace, "disposed", "exit");
        }

        private void DisposeBinding()
        {
            if (disposed) return;
            disposed = true;
            lock (pending) pending.Clear();

            Cleanup(ReleaseShortcut);
            Cleanup(() => hotkeyEditor?.Dispose());
            Cleanup(() =>
            {
                if (toggledHandler != null)
                    toggledField.SetValue(subscribedManager,
                        Delegate.Remove((Delegate)toggledField.GetValue(subscribedManager), toggledHandler));
            });
            Cleanup(() => toolMenu?.Dispose());
            Cleanup(() => trayStatus?.Dispose());
            Cleanup(() => microphoneTool?.Dispose());
            Cleanup(() => overlay?.Dispose());
            Cleanup(() =>
            {
                if (exitHandler != null) exit.RemoveEventHandler(lifetime, exitHandler);
            });
            exitHandler = null;
        }

        private void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { StartupHook.Report(log, trace, "cleanup_error", exception); }
        }

        private void ReleaseShortcut()
        {
            if (hotkey == null) return;
            hotkey.Dispose();
            hotkey = null;
        }

        private void Measure(string stage, long started)
        {
            if (!string.IsNullOrEmpty(trace))
                Trace(trace, stage, ((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency)
                    .ToString("F3", CultureInfo.InvariantCulture));
        }

        internal static void Trace(string path, string stage, string value)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.AppendAllText(path, stage + "," + value.Replace("\r", " ").Replace("\n", " ") + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
