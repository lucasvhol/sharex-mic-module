using System;
using System.Collections;
using System.Reflection;

namespace ShareXMic
{
    internal sealed class TrayStatus : IDisposable
    {
        private const BindingFlags InternalStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private readonly PropertyInfo mainWindow;
        private readonly IDisposable opened;
        private readonly ToolMenu tools;
        private readonly Action onStatus;
        private readonly Action<Exception> onError;

        internal TrayStatus(Assembly shareX, ToolMenu tools, Action onStatus, Action<Exception> onError)
        {
            Type integration = shareX.GetType("ShareX.MainWindowIntegration", true);
            mainWindow = integration.GetProperty("Instance", InternalStatic);
            this.tools = tools;
            this.onStatus = onStatus;
            this.onError = onError;
            Type menuType = Assembly.Load("Avalonia.Controls").GetType("Avalonia.Controls.ContextMenu", true);
            object menuOpened = menuType.GetField("OpenedEvent",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            opened = MicOverlay.HandleRoutedEvent(menuOpened, menuType, this, "OnMenuOpened");
        }

        private void OnMenuOpened(object sender, EventArgs args)
        {
            try
            {
                object host = mainWindow.GetValue(null, null);
                if (host == null || MicOverlay.Read(host, "_trayMenuAnchor") == null) return;
                object menu = MicOverlay.Read(host, "_activeContextMenu");
                if (!ReferenceEquals(menu, sender)) return;

                var items = (IList)MicOverlay.Read(menu, "Items");
                foreach (object existing in items)
                {
                    if (Equals(MicOverlay.Read(existing, "Tag"), "ShareXMic.Status")) return;
                }

                Type itemType = Assembly.Load("Avalonia.Controls").GetType("Avalonia.Controls.MenuItem", true);
                object item = Activator.CreateInstance(itemType);
                MicOverlay.Set(item, "Tag", "ShareXMic.Status");
                MicOverlay.Set(item, "Header", "Microphone status");
                // Use the host's native accent icon, exactly as for its built-in tray items.
                Type icons = Assembly.Load("ShareX.Icons").GetType("ShareX.Icons.AppIcons", true);
                string microphoneIcon = (string)icons.GetField("Microphone").GetRawConstantValue();
                MethodInfo createIcon = host.GetType().GetMethod("CreateAccentMenuIcon", InternalStatic,
                    null, new[] { typeof(string), typeof(double) }, null);
                MicOverlay.Set(item, "Icon", createIcon.Invoke(null, new object[] { microphoneIcon, 16d }));
                EventInfo click = itemType.GetEvent("Click");
                click.AddEventHandler(item, Delegate.CreateDelegate(click.EventHandlerType, this,
                    typeof(TrayStatus).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)));
                items.Insert(Math.Max(0, items.Count - 1), item);
                tools?.AddToTray(host, menu);
            }
            catch (Exception exception) { onError(exception); }
        }

        private void OnClick(object sender, EventArgs args) { onStatus(); }

        public void Dispose() { opened.Dispose(); }
    }
}
