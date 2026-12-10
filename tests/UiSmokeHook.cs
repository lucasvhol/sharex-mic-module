using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal static class StartupHook
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Static | BindingFlags.Instance;
    private static Assembly shareX;
    private static Assembly module;
    private static object dispatcher, background;
    private static MethodInfo post;
    private static string root, preferences;
    private static object tool, editor;
    private static object overlay;
    private static string status;

    public static void Initialize()
    {
        root = Environment.GetEnvironmentVariable("SHAREX_MIC_UI_SMOKE");
        preferences = Environment.GetEnvironmentVariable("SHAREX_MIC_UI_PREFERENCES");
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(preferences)) return;
        shareX = Assembly.GetEntryAssembly();
        object ready = shareX.GetType("ShareX.SingleInstanceCommandRouter").GetField("_ready", All).GetValue(null);
        ((Task)Get(ready, "Task")).ContinueWith(unused =>
        {
            try
            {
                module = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "ShareXMic");
                Type type = Assembly.Load("Avalonia.Base").GetType("Avalonia.Threading.Dispatcher");
                Type priorities = Assembly.Load("Avalonia.Base").GetType("Avalonia.Threading.DispatcherPriority");
                dispatcher = type.GetProperty("UIThread").GetValue(null, null);
                background = priorities.GetField("Background").GetValue(null);
                post = type.GetMethod("Post", new[] { typeof(Action), priorities });
                Next(Phase1);
            }
            catch (Exception error) { Log("error " + error); }
        }, TaskScheduler.Default);
    }

    private static void Phase1()
    {
        Type integration = shareX.GetType("ShareX.MainWindowIntegration");
        object main = integration.GetProperty("Instance", All).GetValue(null, null);
        object button = Items(Get(Get(main, "NavigationPanel"), "Children")).First(x =>
            Get(x, "Tag") != null && string.Equals(Get(Get(x, "Tag"), "Header") as string, "Tools"));
        var create = (Delegate)Get(Get(button, "Tag"), "CreateCategories");
        object system = Items(create.DynamicInvoke()).First(x => Equals(Get(x, "Header"), "System"));
        object entry = Items(Get(system, "Entries")).First(x => Equals(Get(x, "Id"), "ShareXMic.Tool"));
        ((Delegate)Get(entry, "ExecuteAsync")).DynamicInvoke();
        Log("tools entry opened");
        var timer = Assembly.Load("Avalonia.Base").GetType("Avalonia.Threading.DispatcherTimer");
        var method = timer.GetMethod("RunOnce", new[] { typeof(Action), typeof(TimeSpan), background.GetType() });
        method.Invoke(null, new object[] { (Action)(() => Next(Phase2)), TimeSpan.FromMilliseconds(600), background });
    }

    private static void Phase2()
    {
        tool = Window("Microphone");
        IList fields = (IList)Get(Get(tool, "Content"), "Children");
        status = (string)Get(fields[0], "Text");
        Require(status == "Muted" || status == "Unmuted", "Tool status was " + status);
        Set(fields[4], "SelectedIndex", 1);
        Require(File.ReadAllText(Path.Combine(preferences, "settings.json.feedback")) == "Detailed", "Feedback did not save.");
        Set(fields[4], "SelectedIndex", 0);
        Require(File.ReadAllText(Path.Combine(preferences, "settings.json.feedback")) == "Compact", "Feedback did not update.");
        Render(tool, "microphone-tool.png");
        Set(fields[4], "SelectedIndex", 2);
        Require(File.ReadAllText(Path.Combine(preferences, "settings.json.feedback")) == "Off", "Quiet mode did not save.");
        Log("read-only status and saved preference");

        var type = module.GetType("ShareXMic.MicOverlay");
        overlay = Activator.CreateInstance(type, All, null, new object[] { shareX }, null);
        var role = Enum.Parse(module.GetType("ShareXMic.CaptureRole"), "Communications");
        type.GetMethod("Show", All).Invoke(overlay, new[] { (object)true, role, false, false });
        Next(() => Phase3(role));
    }

    private static void Phase3(object role)
    {
        object window = Get(overlay, "window");
        Require((double)Get(window, "Width") == 54, "Compact width is wrong.");
        Render(window, "compact-muted.png");
        overlay.GetType().GetMethod("Show", All).Invoke(overlay, new[] { (object)false, role, true, false });
        Require(ReferenceEquals(window, Get(overlay, "window")), "Overlay was not reused.");
        Next(Phase4);
    }

    private static void Phase4()
    {
        object window = Get(overlay, "window");
        Require((double)Get(window, "Width") == 272, "Detailed width is wrong.");
        Render(window, "detailed-unmuted.png");
        object app = CurrentApplication();
        object previous = Get(app, "RequestedThemeVariant");
        Type theme = Assembly.Load("ShareX.Avalonia").GetType("ShareX.AvaloniaUI.Theming.ThemeManager");
        Set(app, "RequestedThemeVariant", theme.GetField("ShareXLight").GetValue(null));
        var role = Enum.Parse(module.GetType("ShareXMic.CaptureRole"), "Communications");
        overlay.GetType().GetMethod("Show", All).Invoke(overlay, new[] { (object)true, role, true, false });
        Next(() => FinishPreview(previous));
    }

    private static void FinishPreview(object previousTheme)
    {
        Render(Get(overlay, "window"), "detailed-light-muted.png");
        Set(CurrentApplication(), "RequestedThemeVariant", previousTheme);
        ((IDisposable)overlay).Dispose();
        tool.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(tool, null);
        Log("compact and detailed overlay rendered");

        Type integration = shareX.GetType("ShareX.MainWindowIntegration");
        integration.GetMethod("ExecuteCommand", All).Invoke(null,
            new[] { Enum.Parse(shareX.GetType("ShareX.MainFormCommand"), "HotkeySettings") });
        Next(Phase5);
    }

    private static void Phase5()
    {
        Type integration = shareX.GetType("ShareX.HotkeySettingsIntegration");
        editor = integration.GetField("_window", All).GetValue(null);
        Require(editor != null, "ShareX did not open its Hotkey settings.");
        object model = Get(editor, "_viewModel");
        IList rows = (IList)Get(model, "Items");
        object existing = Items(rows).First(x => Equals(Get(Get(x, "SelectedTask"), "Name"), "Toggle microphone status"));
        model.GetType().GetMethod("Add").Invoke(model, null);
        object added = Get(model, "SelectedItem");
        object choice = Items(Get(added, "TaskOptions")).First(x => Equals(Get(x, "Name"), "Toggle microphone status"));
        model.GetType().GetMethod("ChangeTask").Invoke(model, new[] { added, choice });
        model.GetType().GetMethod("ToggleCapture").Invoke(model, new[] { added });
        object gesture = Activator.CreateInstance(shareX.GetType("ShareX.HotkeyGesture"),
            "F10", true, true, false, false);
        model.GetType().GetMethod("ApplyGesture").Invoke(model, new[] { added, gesture });
        Require(((string)Get(added, "HotkeyText")).Contains("F10"), "Native editor did not set the key.");
        Set(model, "SelectedItem", existing);
        model.GetType().GetMethod("RemoveSelected").Invoke(model, null);
        editor.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(editor, null);
        Require(File.ReadAllText(Path.Combine(preferences, "settings.json.hotkeys")) == "6,121", "Shortcut did not save.");
        Log("native hotkey editor added, changed and removed module rows");

        Next(Phase6);
    }

    private static void Phase6()
    {
        bool available = RegisterHotKey(IntPtr.Zero, 1, 0x4006, 121);
        if (available) UnregisterHotKey(IntPtr.Zero, 1);
        Require(!available, "The edited chord was not registered after closing Hotkey settings.");
        Type integration = shareX.GetType("ShareX.MainWindowIntegration");
        integration.GetMethod("ExecuteCommand", All).Invoke(null,
            new[] { Enum.Parse(shareX.GetType("ShareX.MainFormCommand"), "HotkeySettings") });
        Next(Phase7);
    }

    private static void Phase7()
    {
        editor = shareX.GetType("ShareX.HotkeySettingsIntegration").GetField("_window", All).GetValue(null);
        var rows = Items(Get(Get(editor, "_viewModel"), "Items"));
        Require(rows.Any(x => Equals(Get(Get(x, "SelectedTask"), "Name"), "Toggle microphone status") &&
            ((string)Get(x, "HotkeyText")).Contains("F10")), "Saved shortcut was not shown on reopening.");
        editor.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(editor, null);
        Type integration = shareX.GetType("ShareX.MainWindowIntegration");
        object tray = integration.GetProperty("TrayIconService", All).GetValue(null, null);
        ((Delegate)Get(tray, "RightButtonUp")).DynamicInvoke();
        Next(Phase8);
    }

    private static void Phase8()
    {
        Type integration = shareX.GetType("ShareX.MainWindowIntegration");
        object main = integration.GetProperty("Instance", All).GetValue(null, null);
        object trayMenu = Get(main, "_activeContextMenu");
        Require(trayMenu != null, "ShareX did not open its tray menu.");
        object statusItem = Items(Get(trayMenu, "Items")).FirstOrDefault(x => Equals(Get(x, "Tag"), "ShareXMic.Status"));
        Require(statusItem != null, "Tray status action was missing.");
        Log("tray status entry present");
        object click = statusItem.GetType().GetField("ClickEvent", All | BindingFlags.FlattenHierarchy).GetValue(null);
        Type argsType = (Type)Get(click, "EventArgsType");
        object args = Activator.CreateInstance(argsType, click, statusItem);
        statusItem.GetType().GetMethod("RaiseEvent").Invoke(statusItem, new[] { args });
        var timer = Assembly.Load("Avalonia.Base").GetType("Avalonia.Threading.DispatcherTimer");
        timer.GetMethod("RunOnce", new[] { typeof(Action), typeof(TimeSpan), background.GetType() })
            .Invoke(null, new object[] { (Action)(() => Next(Phase9)), TimeSpan.FromMilliseconds(600), background });
    }

    private static void Phase9()
    {
        object badge = Window("ShareX Microphone");
        object card = Get(badge, "Content");
        IList row = (IList)Get(Get(card, "Child"), "Children");
        object title = ((IList)Get(row[1], "Children"))[0];
        string state = (string)Get(title, "Text");
        Require(state == "Microphone muted" || state == "Microphone unmuted", "Tray status did not read the endpoint.");
        Log("tray status checked while toggle feedback was off");
        Log("passed");
    }

    private static object Window(string title)
    {
        object life = Get(CurrentApplication(), "ApplicationLifetime");
        return Items(Get(life, "Windows")).First(x => Equals(Get(x, "Title"), title));
    }

    private static object CurrentApplication()
    {
        return Assembly.Load("Avalonia.Controls").GetType("Avalonia.Application")
            .GetProperty("Current").GetValue(null, null);
    }

    private static void Render(object window, string file)
    {
        Assembly av = Assembly.Load("Avalonia.Base");
        object content = Get(window, "Content");
        object bounds = Get(content, "Bounds");
        object pixels = Activator.CreateInstance(av.GetType("Avalonia.PixelSize"),
            (int)Math.Ceiling((double)Get(bounds, "Width")), (int)Math.Ceiling((double)Get(bounds, "Height")));
        object dpi = Activator.CreateInstance(av.GetType("Avalonia.Vector"), 96.0, 96.0);
        object bitmap = Activator.CreateInstance(av.GetType("Avalonia.Media.Imaging.RenderTargetBitmap"), pixels, dpi);
        try
        {
            bitmap.GetType().GetMethod("Render").Invoke(bitmap, new[] { content });
            using (var stream = File.Create(Path.Combine(root, file)))
            {
                MethodInfo save = bitmap.GetType().GetMethod("Save", new[] { typeof(Stream), typeof(int?) });
                save.Invoke(bitmap, new object[] { stream, null });
            }
        }
        finally { ((IDisposable)bitmap).Dispose(); }
    }

    private static void Next(Action action)
    {
        post.Invoke(dispatcher, new object[] { (Action)(() =>
        {
            try { action(); }
            catch (Exception error) { Log("error " + error); }
        }), background });
    }

    private static IEnumerable<object> Items(object value) { return ((IEnumerable)value).Cast<object>(); }

    private static object Get(object target, string name)
    {
        if (target == null) return null;
        Type type = target.GetType();
        PropertyInfo property = type.GetProperty(name, All);
        return property == null ? type.GetField(name, All).GetValue(target) : property.GetValue(target, null);
    }

    private static void Set(object target, string name, object value)
    {
        target.GetType().GetProperty(name, All).SetValue(target, value, null);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Log(string value)
    {
        File.AppendAllText(Path.Combine(root, "ui.log"), value + Environment.NewLine);
    }

    [DllImport("user32")]
    private static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
    [DllImport("user32")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
