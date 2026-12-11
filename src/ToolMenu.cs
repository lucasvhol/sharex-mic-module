using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;

namespace ShareXMic
{
    internal sealed class ToolMenu : IDisposable
    {
        private const BindingFlags InternalStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private const BindingFlags InternalInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly MethodInfo categoryParent;
        private readonly MethodInfo buildMenuControls;
        private readonly IList buttons;
        private readonly INotifyCollectionChanged changes;
        private readonly Dictionary<object, object> originalTags = new Dictionary<object, object>();
        private readonly object tool;
        private readonly string toolsIcon;
        private readonly Action<Exception> onError;

        internal ToolMenu(Assembly shareX, Action open, Action<Exception> onError)
        {
            this.onError = onError;
            Type builder = shareX.GetType("ShareX.MainMenuBuilder", true);
            categoryParent = builder.GetMethod("CategoryParent", InternalStatic);
            MethodInfo toolFactory = builder.GetMethod("Tool", InternalStatic, null,
                new[] { typeof(string), typeof(string), typeof(string), typeof(Action), typeof(string) }, null);
            Type icons = Assembly.Load("ShareX.Icons").GetType("ShareX.Icons.AppIcons", true);
            toolsIcon = (string)icons.GetField("Wrench").GetRawConstantValue();
            tool = toolFactory.Invoke(null, new object[] { "ShareXMic.Tool", "Microphone",
                icons.GetField("Microphone").GetRawConstantValue(), open, null });

            Type integration = shareX.GetType("ShareX.MainWindowIntegration", true);
            object main = integration.GetProperty("Instance", InternalStatic).GetValue(null, null);
            buildMenuControls = main.GetType().GetMethod("BuildMenuControls", InternalInstance);
            buttons = MicOverlay.Children(MicOverlay.Read(main, "NavigationPanel"));
            foreach (object button in buttons) AddToTools(button);
            changes = (INotifyCollectionChanged)buttons;
            changes.CollectionChanged += OnNavigationChanged;
        }

        private void OnNavigationChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            try
            {
                if (args.Action == NotifyCollectionChangedAction.Reset)
                {
                    originalTags.Clear();
                    foreach (object button in buttons) AddToTools(button);
                    return;
                }
                if (args.OldItems != null)
                    foreach (object removed in args.OldItems) originalTags.Remove(removed);
                if (args.NewItems != null)
                    foreach (object button in args.NewItems) AddToTools(button);
            }
            catch (Exception exception) { onError(exception); }
        }

        private void AddToTools(object button)
        {
            if (originalTags.ContainsKey(button)) return;
            object section = MicOverlay.Read(button, "Tag");
            object categories = MicrophoneCategories(section);
            if (categories == null) return;

            var replacement = Activator.CreateInstance(section.GetType(), MicOverlay.Read(section, "Header"),
                toolsIcon, MicOverlay.Read(section, "CreateChildren"), MicOverlay.Read(section, "IsVisible"), categories);
            MicOverlay.Set(button, "Tag", replacement);
            originalTags.Add(button, section);
        }

        internal void AddToTray(object host, object menu)
        {
            var items = (IList)MicOverlay.Read(menu, "Items");
            for (int index = 0; index < items.Count; index++)
            {
                object entry = MicOverlay.Read(items[index], "Tag");
                object categories = MicrophoneCategories(entry);
                if (categories == null) continue;

                // The tray submenu captures its category factory when ShareX builds the menu item.
                object replacement = categoryParent.Invoke(null, new[] { MicOverlay.Read(entry, "Header"),
                    toolsIcon, categories, MicOverlay.Read(entry, "IsVisible") });
                Array entries = Array.CreateInstance(entry.GetType(), 1);
                entries.SetValue(replacement, 0);
                var controls = (IEnumerable)buildMenuControls.Invoke(host, new object[] { entries, menu });
                items[index] = controls.Cast<object>().Single();
                return;
            }
        }

        private object MicrophoneCategories(object section)
        {
            if (section == null || !Equals(MicOverlay.Read(section, "Icon"), toolsIcon)) return null;
            object original = MicOverlay.Read(section, "CreateCategories");
            if (original == null) return null;

            Type delegateType = original.GetType();
            Type categoryType = delegateType.GetGenericArguments()[0].GetGenericArguments()[0];
            MethodInfo wrap = typeof(ToolMenu).GetMethod("WithMicrophone", InternalInstance)
                .MakeGenericMethod(categoryType);
            return wrap.Invoke(this, new[] { original });
        }

        private Func<IReadOnlyList<T>> WithMicrophone<T>(Func<IReadOnlyList<T>> getCategories)
        {
            return () =>
            {
                var categories = new List<T>(getCategories());
                for (int index = 0; index < categories.Count; index++)
                {
                    object category = categories[index];
                    var entries = new List<object>();
                    bool system = false;
                    foreach (object entry in (IEnumerable)MicOverlay.Read(category, "Entries"))
                    {
                        if (Equals(MicOverlay.Read(entry, "Id"), "MainMenuBuilder_MonitorTest"))
                        {
                            entries.Add(tool);
                            system = true;
                        }
                        entries.Add(entry);
                    }
                    if (!system) continue;
                    Array typed = Array.CreateInstance(tool.GetType(), entries.Count);
                    for (int i = 0; i < entries.Count; i++) typed.SetValue(entries[i], i);
                    categories[index] = (T)Activator.CreateInstance(typeof(T), MicOverlay.Read(category, "Header"), typed);
                    break;
                }
                return categories;
            };
        }

        public void Dispose()
        {
            changes.CollectionChanged -= OnNavigationChanged;
            foreach (var pair in originalTags) MicOverlay.Set(pair.Key, "Tag", pair.Value);
            originalTags.Clear();
        }
    }
}
