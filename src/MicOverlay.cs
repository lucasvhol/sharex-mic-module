using System;
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ShareXMic
{
    internal enum FeedbackMode { Off, Compact, Detailed }

    // The launcher verifies the exact ShareX and Avalonia assemblies before loading this bridge.
    internal sealed class MicOverlay : IDisposable
    {
        private readonly Assembly shareX;
        private readonly Assembly avalonia = Assembly.Load("Avalonia.Base");
        private readonly Assembly controls = Assembly.Load("Avalonia.Controls");
        private readonly Type iconType = Assembly.Load("ShareX.Avalonia")
            .GetType("ShareX.AvaloniaUI.Controls.IconPresenter", true);
        private readonly Type icons = Assembly.Load("ShareX.Icons").GetType("ShareX.Icons.AppIcons", true);
        private object window;
        private object card;
        private object row;
        private object icon;
        private object details;
        private object title;
        private object subtitle;
        private IDisposable closeTimer;

        internal MicOverlay(Assembly shareX)
        {
            this.shareX = shareX;
        }

        internal void Show(bool? muted, CaptureRole role, bool detailed, bool statusRequest)
        {
            string description = muted.HasValue
                ? role == CaptureRole.Communications ? "Default communications microphone" : "Default capture microphone"
                : "Check the default input device";
            ShowCard(muted, description, detailed, statusRequest ? 3200 : detailed ? 2300 : 1150);
        }

        internal void ShowStartup(bool? muted, string shortcut)
        {
            string description = muted.HasValue
                ? shortcut == null ? "Microphone shortcut inactive" : "Shortcut " + shortcut
                : "Check the default input device";
            ShowCard(muted, description, true, 3200);
        }

        internal static string StatusText(bool? muted) => muted switch
        {
            true => "Microphone muted",
            false => "Microphone unmuted",
            null => "Microphone unavailable"
        };

        private void ShowCard(bool? muted, string description, bool detailed, int visibleMilliseconds)
        {
            bool first = window == null;
            if (first) CreateWindow();
            Set(card, "Opacity", 1.0);

            bool dark = IsDark(window);
            UpdateStatusIcon(icon, window, muted);
            Set(card, "Background", Brush(dark ? "#242629" : "#FAFAFC"));
            Set(card, "BorderBrush", Brush(dark ? "#53565F" : "#B7BBC4"));
            Set(title, "Foreground", Brush(dark ? "#F7F7FA" : "#202128"));
            Set(subtitle, "Foreground", Brush(dark ? "#BFC3CA" : "#545B67"));
            Set(title, "Text", StatusText(muted));
            Set(subtitle, "Text", description);
            Set(details, "IsVisible", detailed);
            SetEnum(row, "HorizontalAlignment", detailed ? "Left" : "Center");
            Set(window, "Width", detailed ? 272.0 : 54.0);
            Set(window, "Height", detailed ? 66.0 : 54.0);

            Position(detailed ? 272 : 54, detailed ? 66 : 54);
            if (first)
            {
                window.GetType().GetMethod("Show", Type.EmptyTypes).Invoke(window, null);
                object handle = window.GetType().GetMethod("TryGetPlatformHandle").Invoke(window, null);
                if (handle != null)
                {
                    IntPtr hwnd = (IntPtr)Read(handle, "Handle");
                    long style = GetWindowLongPtr(hwnd, -20).ToInt64(); // GWL_EXSTYLE
                    SetWindowLongPtr(hwnd, -20, new IntPtr(style | 0x08000020)); // NOACTIVATE | TRANSPARENT
                }
            }
            ResetTimer(visibleMilliseconds);
        }

        private void CreateWindow()
        {
            window = Control("Window");
            Set(window, "ShowActivated", false);
            Set(window, "ShowInTaskbar", false);
            Set(window, "CanResize", false);
            Set(window, "Topmost", true);
            SetEnum(window, "WindowDecorations", "None");
            var transparency = window.GetType().GetProperty("TransparencyLevelHint");
            Type level = transparency.PropertyType.GetGenericArguments()[0];
            var hints = Array.CreateInstance(level, 1);
            hints.SetValue(NamedValue(level, "Transparent"), 0);
            transparency.SetValue(window, hints, null);
            Set(window, "Background", Brush("#00000000"));
            Set(window, "Title", "ShareX Microphone");

            card = Control("Border");
            Set(card, "CornerRadius", Value("Avalonia.CornerRadius", 13.0));
            Set(card, "Padding", Value("Avalonia.Thickness", 12.0));
            Set(card, "BorderThickness", Value("Avalonia.Thickness", 1.0));
            Set(card, "IsHitTestVisible", false);
            var transitions = (IList)Activator.CreateInstance(avalonia.GetType("Avalonia.Animation.Transitions", true));
            object fade = Activator.CreateInstance(avalonia.GetType("Avalonia.Animation.DoubleTransition", true));
            Set(fade, "Property", avalonia.GetType("Avalonia.Visual", true).GetField("OpacityProperty").GetValue(null));
            Set(fade, "Duration", TimeSpan.FromMilliseconds(140));
            transitions.Add(fade);
            Set(card, "Transitions", transitions);

            row = Control("StackPanel");
            SetEnum(row, "Orientation", "Horizontal");
            SetEnum(row, "VerticalAlignment", "Center");
            Set(row, "Spacing", 11.0);

            icon = CreateIcon("Microphone", 23);
            SetEnum(icon, "VerticalAlignment", "Center");
            details = Control("StackPanel");
            SetEnum(details, "VerticalAlignment", "Center");
            Set(details, "Spacing", 2.0);
            title = Control("TextBlock");
            Set(title, "FontSize", 14.0);
            SetEnum(title, "FontWeight", "SemiBold");
            subtitle = Control("TextBlock");
            Set(subtitle, "FontSize", 11.0);
            Children(details).Add(title);
            Children(details).Add(subtitle);
            Children(row).Add(icon);
            Children(row).Add(details);
            Set(card, "Child", row);
            Set(window, "Content", card);
        }

        private static bool IsDark(object owner) => !Convert.ToString(Read(owner, "ActualThemeVariant"))
            .EndsWith("Light", StringComparison.OrdinalIgnoreCase);

        internal void UpdateStatusIcon(object control, object owner, bool? muted)
        {
            bool dark = IsDark(owner);
            string color = muted switch
            {
                true => dark ? "#FF9C9C" : "#A52838",
                false => dark ? "#83E9B8" : "#087453",
                null => dark ? "#FFC879" : "#875300"
            };
            Set(control, "Icon", IconName(muted == false ? "Microphone" : "MicrophoneOff"));
            Set(control, "Foreground", Brush(color));
        }

        internal object CreateIcon(string name, double size)
        {
            object control = Activator.CreateInstance(iconType);
            Set(control, "Icon", IconName(name));
            Set(control, "FontSize", size);
            return control;
        }

        private string IconName(string field) { return (string)icons.GetField(field).GetRawConstantValue(); }

        private void Position(int width, int height)
        {
            const BindingFlags internalStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type state = shareX.GetType("ShareX.ApplicationState", true);
            object task = state.GetProperty("DefaultTaskSettings", internalStatic).GetValue(null, null);
            object general = Read(task, "GeneralSettings");
            string placement = Read(general, "ToastWindowPlacement").ToString();
            string monitor = Read(general, "ToastWindowMonitor").ToString();

            object screens = Read(window, "Screens");
            object screen = null;
            if (monitor == "ActiveMonitor")
            {
                CursorPoint cursor;
                if (GetCursorPos(out cursor))
                {
                    object point = Value("Avalonia.PixelPoint", cursor.X, cursor.Y);
                    screen = screens.GetType().GetMethod("ScreenFromPoint", new[] { point.GetType() })
                        .Invoke(screens, new[] { point });
                }
            }
            else if (monitor == "SpecificMonitor")
            {
                string device = Read(general, "ToastWindowMonitorDeviceName") as string;
                foreach (object candidate in (IEnumerable)Read(screens, "All"))
                {
                    // The exact ShareX version exposes the device-name helper for its own toast placement.
                    Type desktop = Assembly.Load("ShareX.HelpersLib").GetType("ShareX.HelpersLib.DesktopScreen", true);
                    string name = desktop.GetMethod("GetDeviceName", internalStatic)
                        .Invoke(null, new[] { candidate }) as string;
                    if (!string.IsNullOrEmpty(device) && string.Equals(device, name, StringComparison.OrdinalIgnoreCase))
                    {
                        screen = candidate;
                        break;
                    }
                }
            }
            screen = screen ?? Read(screens, "Primary");
            if (screen == null) return;

            object area = Read(screen, "WorkingArea");
            double scale = (double)Read(screen, "Scaling");
            int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
            int margin = (int)Math.Round(14 * scale);
            int left = (int)Read(area, "X"), top = (int)Read(area, "Y");
            int spanX = (int)Read(area, "Width"), spanY = (int)Read(area, "Height");
            int x = placement.EndsWith("Left") ? left + margin : placement.EndsWith("Center") ?
                left + (spanX - w) / 2 : left + spanX - w - margin;
            int y = placement.StartsWith("Top") ? top + margin : placement.StartsWith("Middle") ?
                top + (spanY - h) / 2 : top + spanY - h - margin;
            Set(window, "Position", Value("Avalonia.PixelPoint", x, y));
        }

        private void ResetTimer(int milliseconds)
        {
            if (closeTimer != null) closeTimer.Dispose();
            closeTimer = Once(() =>
            {
                Set(card, "Opacity", 0.0);
                closeTimer = Once(Dispose, 155);
            }, milliseconds);
        }

        private IDisposable Once(Action callback, int milliseconds)
        {
            Type timer = avalonia.GetType("Avalonia.Threading.DispatcherTimer", true);
            Type priority = avalonia.GetType("Avalonia.Threading.DispatcherPriority", true);
            MethodInfo runOnce = timer.GetMethod("RunOnce", new[] { typeof(Action), typeof(TimeSpan), priority });
            return (IDisposable)runOnce.Invoke(null, new object[] { callback,
                TimeSpan.FromMilliseconds(milliseconds), priority.GetField("Normal").GetValue(null) });
        }

        public void Dispose()
        {
            if (closeTimer != null) closeTimer.Dispose();
            closeTimer = null;
            if (window == null) return;
            object closing = window;
            window = card = row = icon = details = title = subtitle = null;
            closing.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(closing, null);
        }

        internal object Control(string name)
        {
            return Activator.CreateInstance(controls.GetType("Avalonia.Controls." + name, true));
        }

        internal object Value(string name, params object[] args)
        {
            return Activator.CreateInstance(avalonia.GetType(name, true), args);
        }

        private object Brush(string value)
        {
            return avalonia.GetType("Avalonia.Media.Brush", true)
                .GetMethod("Parse", new[] { typeof(string) }).Invoke(null, new object[] { value });
        }

        internal static IList Children(object panel) { return (IList)Read(panel, "Children"); }

        internal static object Read(object owner, string name)
        {
            const BindingFlags members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = owner.GetType();
            PropertyInfo property = type.GetProperty(name, members);
            return property == null ? type.GetField(name, members).GetValue(owner) : property.GetValue(owner, null);
        }

        internal static void Set(object owner, string name, object value)
        {
            owner.GetType().GetProperty(name).SetValue(owner, value, null);
        }

        internal static IDisposable HandleRoutedEvent(object routedEvent, Type owner, object observer, string handler)
        {
            Type args = (Type)Read(routedEvent, "EventArgsType");
            Type callbackType = typeof(EventHandler<>).MakeGenericType(args);
            Delegate callback = Delegate.CreateDelegate(callbackType, observer,
                observer.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic));
            object routes = Read(routedEvent, "RoutingStrategies");
            Type eventType = routedEvent.GetType();
            MethodInfo attach = eventType.GetMethod("AddClassHandler",
                new[] { typeof(Type), callbackType, routes.GetType(), typeof(bool) });
            return (IDisposable)attach.Invoke(routedEvent, new[] { owner, (object)callback, routes, false });
        }

        internal static void SetEnum(object owner, string name, string value)
        {
            PropertyInfo property = owner.GetType().GetProperty(name);
            property.SetValue(owner, NamedValue(property.PropertyType, value), null);
        }

        private static object NamedValue(Type type, string name)
        {
            if (type.IsEnum) return Enum.Parse(type, name);
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Static);
            return field == null ? type.GetProperty(name).GetValue(null, null) : field.GetValue(null);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorPoint { internal int X, Y; }

        [DllImport("user32")]
        private static extern bool GetCursorPos(out CursorPoint cursor);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    }
}
