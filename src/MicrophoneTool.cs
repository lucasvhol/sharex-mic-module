using System;
using System.Reflection;

namespace ShareXMic
{
    internal sealed class MicrophoneTool : IDisposable
    {
        private readonly MicOverlay ui;
        private readonly CaptureRole role;
        private readonly Action<Action<bool?, string>> readStatus;
        private readonly Func<FeedbackMode> getFeedback;
        private readonly Action<FeedbackMode> setFeedback;
        private readonly Func<bool> getStartupNotification;
        private readonly Action<bool> setStartupNotification;
        private readonly Action<Exception> onError;
        private object window;
        private object status;
        private object statusIcon;
        private object startupNotification;
        private object feedback;
        private object settingHint;
        private bool updating;

        internal MicrophoneTool(MicOverlay ui, CaptureRole role, Action<Action<bool?, string>> readStatus,
            Func<FeedbackMode> getFeedback, Action<FeedbackMode> setFeedback,
            Func<bool> getStartupNotification, Action<bool> setStartupNotification, Action<Exception> onError)
        {
            this.ui = ui;
            this.role = role;
            this.readStatus = readStatus;
            this.getFeedback = getFeedback;
            this.setFeedback = setFeedback;
            this.getStartupNotification = getStartupNotification;
            this.setStartupNotification = setStartupNotification;
            this.onError = onError;
        }

        internal void Open()
        {
            if (window == null) Create();
            window.GetType().GetMethod("Show", Type.EmptyTypes).Invoke(window, null);
            window.GetType().GetMethod("Activate", Type.EmptyTypes).Invoke(window, null);
            Refresh();
        }

        private void Create()
        {
            window = ui.Control("Window");
            MicOverlay.Set(window, "Title", "Microphone");
            MicOverlay.Set(window, "WindowStartupLocation", Enum.Parse(
                window.GetType().GetProperty("WindowStartupLocation").PropertyType, "CenterScreen"));
            MicOverlay.Set(window, "Width", 380.0);
            MicOverlay.Set(window, "SizeToContent", Enum.Parse(
                window.GetType().GetProperty("SizeToContent").PropertyType, "Height"));
            MicOverlay.Set(window, "CanResize", false);
            AddEvent(window, "Closed", "OnClosed");

            object column = ui.Control("StackPanel");
            MicOverlay.Set(column, "Margin", ui.Value("Avalonia.Thickness", 22.0));
            MicOverlay.Set(column, "Spacing", 10.0);
            status = Text("Checking microphone…", 18);
            MicOverlay.SetEnum(status, "FontWeight", "SemiBold");
            object header = ui.Control("StackPanel");
            MicOverlay.SetEnum(header, "Orientation", "Horizontal");
            MicOverlay.Set(header, "Spacing", 9.0);
            statusIcon = ui.CreateIcon("Microphone", 20.0);
            MicOverlay.SetEnum(statusIcon, "VerticalAlignment", "Center");
            MicOverlay.Children(header).Add(statusIcon);
            MicOverlay.Children(header).Add(status);
            MicOverlay.Children(column).Add(header);
            MicOverlay.Children(column).Add(Text(role == CaptureRole.Communications ?
                "Default communications microphone" : "Default capture microphone", 13));

            object refresh = ui.Control("Button");
            MicOverlay.Set(refresh, "Content", "Refresh status");
            AddEvent(refresh, "Click", "OnRefresh");
            MicOverlay.Children(column).Add(refresh);

            MicOverlay.Children(column).Add(Text("Toggle notification", 14));
            feedback = ui.Control("ComboBox");
            MicOverlay.Set(feedback, "MinWidth", 150.0);
            MicOverlay.Set(feedback, "ItemsSource", new[] { "Compact", "Detailed", "Off" });
            UpdateSelection();
            AddEvent(feedback, "SelectionChanged", "OnFeedbackChanged");
            MicOverlay.Children(column).Add(feedback);
            settingHint = Text("", 12);
            MicOverlay.Children(column).Add(settingHint);
            UpdateHint(getFeedback());
            startupNotification = ui.Control("CheckBox");
            MicOverlay.Set(startupNotification, "Content", "Show startup notification");
            MicOverlay.Set(startupNotification, "IsChecked", getStartupNotification());
            AddEvent(startupNotification, "IsCheckedChanged", "OnStartupNotificationChanged");
            MicOverlay.Children(column).Add(startupNotification);
            MicOverlay.Set(window, "Content", column);
        }

        private object Text(string value, double size)
        {
            object text = ui.Control("TextBlock");
            MicOverlay.Set(text, "Text", value);
            MicOverlay.Set(text, "FontSize", size);
            return text;
        }

        private void AddEvent(object owner, string name, string handler)
        {
            EventInfo e = owner.GetType().GetEvent(name);
            e.AddEventHandler(owner, Delegate.CreateDelegate(e.EventHandlerType, this,
                typeof(MicrophoneTool).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)));
        }

        private void OnRefresh(object sender, EventArgs args) { Refresh(); }

        private void Refresh()
        {
            object current = window;
            readStatus((muted, error) =>
            {
                if (!ReferenceEquals(current, window)) return;
                UpdateStatus(muted);
            });
        }

        internal void UpdateStatus(bool? muted)
        {
            if (status == null) return;
            MicOverlay.Set(status, "Text", muted switch
            {
                true => "Muted",
                false => "Unmuted",
                null => "Microphone unavailable"
            });
            ui.UpdateStatusIcon(statusIcon, window, muted);
        }

        private void OnStartupNotificationChanged(object sender, EventArgs args)
        {
            if (updating) return;
            try { setStartupNotification(MicOverlay.Read(startupNotification, "IsChecked") is true); }
            catch (Exception exception)
            {
                onError(exception);
                updating = true;
                try { MicOverlay.Set(startupNotification, "IsChecked", getStartupNotification()); }
                finally { updating = false; }
                MicOverlay.Set(settingHint, "Text", "Could not save the startup notification setting.");
            }
        }

        private void OnFeedbackChanged(object sender, EventArgs args)
        {
            if (updating) return;
            int index = (int)MicOverlay.Read(feedback, "SelectedIndex");
            if (index < 0 || index > 2) return;
            var value = (FeedbackMode)((index + 1) % 3);
            try
            {
                setFeedback(value);
                UpdateHint(value);
            }
            catch (Exception exception)
            {
                onError(exception);
                UpdateSelection();
                MicOverlay.Set(settingHint, "Text", "Could not save the notification setting.");
            }
        }

        private void UpdateSelection()
        {
            updating = true;
            try { MicOverlay.Set(feedback, "SelectedIndex", ((int)getFeedback() + 2) % 3); }
            finally { updating = false; }
        }

        private void UpdateHint(FeedbackMode mode)
        {
            MicOverlay.Set(settingHint, "Text", mode == FeedbackMode.Off ? "Show errors only." :
                mode == FeedbackMode.Compact ? "Show a microphone icon after each toggle." :
                "Show the icon, mute state, and microphone role.");
        }

        private void OnClosed(object sender, EventArgs args)
        {
            window = status = statusIcon = feedback = settingHint = startupNotification = null;
        }

        public void Dispose()
        {
            if (window != null) window.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(window, null);
        }
    }
}
