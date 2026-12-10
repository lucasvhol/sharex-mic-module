using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ShareXMic;

internal static class StartupHook
{
    public static void Initialize()
    {
        string options = Environment.GetEnvironmentVariable("SHAREX_MIC_OPTIONS");
        string trace = Environment.GetEnvironmentVariable("SHAREX_MIC_TRACE");
        string feedbackPath = Environment.GetEnvironmentVariable("SHAREX_MIC_FEEDBACK_PATH");
        Environment.SetEnvironmentVariable("SHAREX_MIC_OPTIONS", null);
        Environment.SetEnvironmentVariable("SHAREX_MIC_TRACE", null);
        Environment.SetEnvironmentVariable("SHAREX_MIC_FEEDBACK_PATH", null);

        // Scope the opt-in to this ShareX process, including when ShareX starts a helper.
        var remaining = new List<string>();
        string hooks = Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS") ?? "";
        string thisHook = typeof(StartupHook).Assembly.Location;
        foreach (string entry in hooks.Split(Path.PathSeparator))
            if (entry.Length > 0 && !string.Equals(entry, thisHook, StringComparison.OrdinalIgnoreCase))
                remaining.Add(entry);
        Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS",
            remaining.Count == 0 ? null : string.Join(Path.PathSeparator.ToString(), remaining));

        if (string.IsNullOrEmpty(options)) return;
        try
        {
            ShareXBridge.Trace(trace, "loaded", Environment.Version.ToString());
            new ShareXBridge(Assembly.GetEntryAssembly(), options, trace, feedbackPath).WaitForShareX();
        }
        catch (Exception exception)
        {
            ShareXBridge.Trace(trace, "startup_error", exception.GetBaseException().Message);
        }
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
        private readonly int key;
        private readonly int modifiers;
        private readonly CaptureRole role;
        private readonly bool intercept;
        private readonly bool sound;
        private readonly string feedbackPath;
        private FeedbackMode feedback;
        private readonly bool showReady;
        private readonly Queue<Request> pending = new Queue<Request>();
        private readonly long startup = Stopwatch.GetTimestamp();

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

        internal ShareXBridge(Assembly shareX, string options, string trace, string feedbackPath)
        {
            if (shareX == null || shareX.GetName().Name != "ShareX")
                throw new InvalidOperationException("The module requires the ShareX host.");
            this.shareX = shareX;
            this.trace = trace;
            this.feedbackPath = feedbackPath;
            string[] parts = options.Split(',');
            modifiers = int.Parse(parts[0], CultureInfo.InvariantCulture);
            key = int.Parse(parts[1], CultureInfo.InvariantCulture);
            role = (CaptureRole)int.Parse(parts[2], CultureInfo.InvariantCulture);
            intercept = parts[3] == "Hook";
            sound = parts[4] == "1";
            if (parts[5] == "1") feedback = FeedbackMode.Compact;
            else if (!Enum.TryParse(parts[5], true, out feedback)) feedback = FeedbackMode.Off;
            showReady = feedback != FeedbackMode.Off && parts.Length > 6 && parts[6] == "1";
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
                    Trace(trace, "startup_error", exception.GetBaseException().Message);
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
                string message = exception.GetBaseException().Message;
                Trace(trace, "binding_error", message);
                Notify("Microphone shortcut unavailable. " + message);
                DisposeBinding();
            }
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
                trayStatus = new TrayStatus(shareX, () => ReadStatus(ShowStatus), MenuError);
            }
            catch (Exception exception) { MenuError(exception); }
        }

        private void MenuError(Exception exception)
        {
            Trace(trace, "menu_error", exception.GetBaseException().Message);
        }

        private void OpenTool()
        {
            try
            {
                if (microphoneTool == null)
                    microphoneTool = new MicrophoneTool(GetOverlay(), role, ReadStatus, () => feedback, SaveFeedback,
                        exception => Trace(trace, "settings_error", exception.GetBaseException().Message));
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

        internal static void WritePreference(string path, string value)
        {
            if (!string.IsNullOrEmpty(path))
            {
                string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(staged, value);
                    if (File.Exists(path))
                        typeof(File).GetMethod("Move", new[] { typeof(string), typeof(string), typeof(bool) })
                            .Invoke(null, new object[] { staged, path, true });
                    else File.Move(staged, path);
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
            if (showReady && caption != null) NotifyReady(caption);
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
            Trace(trace, "binding_error", message);
            Notify("Microphone shortcut unavailable. " + message);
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

        private void NotifyReady(string caption)
        {
            try
            {
                toast.Invoke(null, new object[] { "Shortcut ready: " + caption,
                    "ShareX Microphone", 2500 });
            }
            catch (Exception exception) { Trace(trace, "feedback_error", exception.GetBaseException().Message); }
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
                        PostFeedback(() => Notify("Microphone state could not be verified. " + error));
                        Trace(trace, "toggle_error", error);
                    }
                    else PostFeedback(() => request.Status(null, error));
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
            if (muted.HasValue) ShowFeedback(muted.Value, true, true);
            else Notify("Microphone state could not be read. " + error);
        }

        private void ShowFeedback(bool muted, bool detailed, bool statusRequest)
        {
            try { GetOverlay().Show(muted, role, detailed, statusRequest); }
            catch (Exception exception)
            {
                Trace(trace, "overlay_error", exception.GetBaseException().Message);
                if (overlay != null) overlay.Dispose();
                Notify(muted ? "Microphone muted" : "Microphone unmuted");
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
            disposed = true;
            ReleaseShortcut();
            if (hotkeyEditor != null) hotkeyEditor.Dispose();
            if (toggledHandler != null)
                toggledField.SetValue(subscribedManager,
                    Delegate.Remove((Delegate)toggledField.GetValue(subscribedManager), toggledHandler));
            if (toolMenu != null) toolMenu.Dispose();
            if (trayStatus != null) trayStatus.Dispose();
            if (microphoneTool != null) microphoneTool.Dispose();
            if (overlay != null) overlay.Dispose();
            if (exitHandler != null)
            {
                exit.RemoveEventHandler(lifetime, exitHandler);
                exitHandler = null;
            }
            lock (pending) pending.Clear();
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
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
