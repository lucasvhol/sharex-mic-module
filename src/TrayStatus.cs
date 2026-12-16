using System;
using System.Collections;
using System.Linq;
using System.Reflection;

namespace ShareXMic
{
    internal sealed class TrayStatus : IDisposable
    {
        private const BindingFlags InternalStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private readonly PropertyInfo mainWindow;
        private readonly IDisposable opened;
        private readonly ToolMenu tools;
        private readonly object statusEntry;
        private readonly MethodInfo buildMenuControls;
        private readonly Action<Exception> onError;

        internal TrayStatus(Assembly shareX, ToolMenu tools, Action onStatus, Action<Exception> onError)
        {
            Type integration = shareX.GetType("ShareX.MainWindowIntegration", true);
            mainWindow = integration.GetProperty("Instance", InternalStatic);
            this.tools = tools;
            Type builder = shareX.GetType("ShareX.MainMenuBuilder", true);
            MethodInfo factory = builder.GetMethod("Tool", InternalStatic, null,
                new[] { typeof(string), typeof(string), typeof(string), typeof(Action), typeof(string) }, null);
            Type icons = Assembly.Load("ShareX.Icons").GetType("ShareX.Icons.AppIcons", true);
            string microphoneIcon = (string)icons.GetField("Microphone").GetRawConstantValue();
            statusEntry = factory.Invoke(null, new object[] { "ShareXMic.Status", "Microphone status",
                microphoneIcon, onStatus, null });
            buildMenuControls = shareX.GetType("ShareX.MainWindow", true).GetMethod("BuildMenuControls",
                BindingFlags.Instance | BindingFlags.NonPublic);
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
                    if (ReferenceEquals(MicOverlay.Read(existing, "Tag"), statusEntry)) return;
                }

                // Build the entire row through ShareX so its compact style and click behavior match native items.
                Array entries = Array.CreateInstance(statusEntry.GetType(), 1);
                entries.SetValue(statusEntry, 0);
                var controls = (IEnumerable)buildMenuControls.Invoke(host, new object[] { entries, menu });
                object item = controls.Cast<object>().Single();
                items.Insert(Math.Max(0, items.Count - 1), item);
                tools?.AddToTray(host, menu);
            }
            catch (Exception exception) { onError(exception); }
        }

        public void Dispose() { opened.Dispose(); }
    }
}
