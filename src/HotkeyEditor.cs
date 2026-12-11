using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace ShareXMic
{
    internal sealed class HotkeyEditor : IDisposable
    {
        private const int TaskOption = 0x534D0001;
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly Type rowType;
        private readonly Type gestureType;
        private readonly object option;
        private readonly FieldInfo rowSource;
        private readonly FieldInfo rowOptions;
        private readonly Func<int, int, Hotkey> register;
        private readonly Action<Action> post;
        private readonly Action<Exception> onError;
        private readonly Action openTool;
        private readonly string path;
        private readonly List<Binding> bindings = new List<Binding>();
        private readonly List<Hotkey> registered = new List<Hotkey>();
        private readonly IDisposable opened;
        private object window;
        private bool disposed;
        private bool edited;

        private sealed class Binding
        {
            internal int Modifiers, Key;
            internal string Display;
            internal bool Registered, Failed;
        }

        internal HotkeyEditor(Assembly shareX, int defaultModifiers, int defaultKey, string path,
            Func<int, int, Hotkey> register, Action<Action> post, Action openTool, Action<Exception> onError)
        {
            this.path = path;
            this.register = register;
            this.post = post;
            this.openTool = openTool;
            this.onError = onError;
            rowType = shareX.GetType("ShareX.HotkeySettingsItem", true);
            gestureType = shareX.GetType("ShareX.HotkeyGesture", true);
            rowSource = rowType.GetField("<Source>k__BackingField", Fields);
            rowOptions = rowType.GetField("<TaskOptions>k__BackingField", Fields);
            string icon = (string)Assembly.Load("ShareX.Icons").GetType("ShareX.Icons.AppIcons", true)
                .GetField("Microphone").GetRawConstantValue();
            option = Activator.CreateInstance(shareX.GetType("ShareX.HotkeyTaskOption", true),
                TaskOption, "Toggle microphone status", "System", icon);

            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] pieces = line.Split(',');
                    int modifiers, key;
                    if (pieces.Length == 2 && int.TryParse(pieces[0], out modifiers) &&
                        int.TryParse(pieces[1], out key) && modifiers >= 0 && modifiers <= 15 && key >= 0 && key <= 255)
                        bindings.Add(BindingFor(modifiers, key));
                }
            }
            else bindings.Add(BindingFor(defaultModifiers, defaultKey));

            Type windowType = Assembly.Load("Avalonia.Controls").GetType("Avalonia.Controls.Window", true);
            Type editorType = shareX.GetType("ShareX.HotkeySettingsWindow", true);
            object windowOpened = windowType.GetField("WindowOpenedEvent").GetValue(null);
            opened = MicOverlay.HandleRoutedEvent(windowOpened, editorType, this, "OnOpened");
        }

        internal void Bind()
        {
            Release();
            if (disposed || window != null) return;
            var chords = new HashSet<(int Modifiers, int Key)>();
            foreach (Binding binding in bindings)
            {
                binding.Registered = binding.Failed = false;
                if (!AllowedKey(binding.Key) || binding.Modifiers == 0) continue;
                try
                {
                    var chord = (binding.Modifiers, binding.Key);
                    if (chords.Contains(chord))
                        throw new InvalidOperationException("This shortcut is already assigned to Toggle microphone status.");
                    Hotkey hotkey = register(binding.Modifiers, binding.Key);
                    if (hotkey == null) continue; // ShareX disabled hotkeys.
                    registered.Add(hotkey);
                    chords.Add(chord);
                    binding.Registered = true;
                }
                catch (Exception exception) { binding.Failed = true; onError(exception); }
            }
        }

        private void OnOpened(object sender, EventArgs args)
        {
            if (disposed || ReferenceEquals(window, sender)) return;
            try
            {
                object model = MicOverlay.Read(sender, "_viewModel");
                if (model == null) return;
                FieldInfo serviceField = model.GetType().GetField("_service", Fields);
                object original = serviceField.GetValue(model);
                object serviceOptions = MicOverlay.Read(original, "_taskOptions");
                Array options = AddOption(serviceOptions);
                object proxy = CreateProxy(serviceField.FieldType,
                    (method, values) => Handle(original, options, method, values));
                var rows = (IList)MicOverlay.Read(model, "Items");
                foreach (object row in rows) rowOptions.SetValue(row, options);
                foreach (Binding binding in bindings) rows.Add(CreateRow(binding, options));

                serviceField.SetValue(model, proxy);
                edited = false;
                window = sender;
                window.GetType().GetEvent("Closed").AddEventHandler(window, new EventHandler(OnClosed));
                Release();
            }
            catch (Exception exception) { onError(exception); }
        }

        private object Handle(object original, Array options, MethodInfo method, object[] args)
        {
            if (method.Name == "GetItems")
            {
                var rows = new List<object>();
                foreach (object item in (IEnumerable)method.Invoke(original, args))
                {
                    rowOptions.SetValue(item, options);
                    rows.Add(item);
                }
                foreach (Binding existing in bindings) rows.Add(CreateRow(existing, options));
                Array result = Array.CreateInstance(rowType, rows.Count);
                for (int i = 0; i < rows.Count; i++) result.SetValue(rows[i], i);
                return result;
            }

            object row = args != null && args.Length > 0 && rowType.IsInstanceOfType(args[0]) ? args[0] : null;
            Binding binding = row == null ? null : rowSource.GetValue(row) as Binding;

            if (method.Name == "SetTask" && (int)args[1] == TaskOption)
            {
                if (binding != null) return null;
                object info = MicOverlay.Read(rowSource.GetValue(row), "HotkeyInfo");
                binding = BindingFor(Convert.ToInt32(MicOverlay.Read(info, "ModifiersEnum")),
                    Convert.ToInt32(MicOverlay.Read(info, "KeyCode")));
                original.GetType().GetMethod("Remove").Invoke(original, new[] { row });
                bindings.Add(binding);
                edited = true;
                rowSource.SetValue(row, binding);
                return null;
            }

            if (binding != null)
            {
                switch (method.Name)
                {
                    case "Refresh": Refresh(row, binding); return null;
                    case "EditTask": openTool(); return null;
                    case "SetHotkey": return SetGesture(original, binding, args[1], (bool)args[2]);
                    case "FinalizeHotkey":
                        FinalizeBinding(binding);
                        return null;
                    case "Remove": bindings.Remove(binding); edited = true; return null;
                    case "Duplicate":
                        var duplicate = BindingFor(0, 0);
                        bindings.Add(duplicate);
                        edited = true;
                        return CreateRow(duplicate, options);
                    case "Move": return null; // The module's shortcuts are restored as a group.
                    case "SetTask":
                        object stock = original.GetType().GetMethod("Add").Invoke(original, null);
                        object source = rowSource.GetValue(stock);
                        object info = MicOverlay.Read(source, "HotkeyInfo");
                        ApplyInfo(info, binding);
                        rowSource.SetValue(row, source);
                        bindings.Remove(binding);
                        edited = true;
                        object manager = MicOverlay.Read(original, "_manager");
                        manager.GetType().GetMethod("RegisterHotkey").Invoke(manager, new[] { source });
                        break;
                }
            }

            object nativeResult = method.Invoke(original, args);
            if (nativeResult != null && rowType.IsInstanceOfType(nativeResult)) rowOptions.SetValue(nativeResult, options);
            return nativeResult;
        }

        private bool SetGesture(object original, Binding binding, object gesture, bool finalize)
        {
            if (!gestureType.IsInstanceOfType(gesture)) return false;
            object code = original.GetType().GetMethod("ConvertGesture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new[] { gesture });
            int key = Convert.ToInt32(code) & 0xffff;
            int modifiers = ((bool)MicOverlay.Read(gesture, "Alt") ? 1 : 0) |
                ((bool)MicOverlay.Read(gesture, "Control") ? 2 : 0) |
                ((bool)MicOverlay.Read(gesture, "Shift") ? 4 : 0) |
                ((bool)MicOverlay.Read(gesture, "Win") ? 8 : 0);
            bool complete = AllowedKey(key) && modifiers != 0;
            binding.Key = finalize && !complete ? 0 : key;
            binding.Modifiers = binding.Key == 0 && finalize ? 0 : modifiers;
            binding.Display = Format(binding.Modifiers, binding.Key);
            binding.Failed = binding.Registered = false;
            edited = true;
            return complete;
        }

        private void FinalizeBinding(Binding binding)
        {
            if (!AllowedKey(binding.Key) || binding.Modifiers == 0)
            {
                binding.Key = 0;
                binding.Modifiers = 0;
                binding.Display = "";
                return;
            }
            try
            {
                using (Hotkey test = register(binding.Modifiers, binding.Key))
                    binding.Registered = test != null;
            }
            catch (Exception) { binding.Failed = true; }
        }

        private static bool AllowedKey(int key)
        {
            return key > 0 && key <= 255 && key != 0x10 && key != 0x11 && key != 0x12 &&
                key != 0x5b && key != 0x5c && key != 0x7b;
        }

        private static void ApplyInfo(object info, Binding binding)
        {
            int code = binding.Key | ((binding.Modifiers & 1) != 0 ? 0x40000 : 0) |
                ((binding.Modifiers & 2) != 0 ? 0x20000 : 0) | ((binding.Modifiers & 4) != 0 ? 0x10000 : 0);
            Type keyType = info.GetType().GetProperty("Hotkey").PropertyType;
            MicOverlay.Set(info, "Hotkey", Enum.ToObject(keyType, code));
            MicOverlay.Set(info, "Win", (binding.Modifiers & 8) != 0);
        }

        private Array AddOption(object original)
        {
            var list = new List<object>();
            foreach (object entry in (IEnumerable)original) list.Add(entry);
            Array options = Array.CreateInstance(option.GetType(), list.Count + 1);
            for (int i = 0; i < list.Count; i++) options.SetValue(list[i], i);
            options.SetValue(option, list.Count);
            return options;
        }

        private object CreateRow(Binding binding, Array options)
        {
            object row = Activator.CreateInstance(rowType, binding, options);
            Refresh(row, binding);
            return row;
        }

        private void Refresh(object row, Binding binding)
        {
            MicOverlay.Set(row, "SelectedTask", option);
            MicOverlay.Set(row, "HotkeyText", binding.Display);
            MicOverlay.Set(row, "IsCustomized", true);
            Type state = rowType.GetProperty("RegistrationState").PropertyType;
            MicOverlay.Set(row, "RegistrationState", Enum.Parse(state, binding.Failed ? "Failed" :
                binding.Registered ? "Registered" : "NotConfigured"));
        }

        private static Binding BindingFor(int modifiers, int key)
        {
            return new Binding { Modifiers = modifiers, Key = key, Display = Format(modifiers, key) };
        }

        private static string Format(int modifiers, int key)
        {
            var parts = new List<string>();
            if ((modifiers & 8) != 0) parts.Add("Win");
            if ((modifiers & 2) != 0) parts.Add("Ctrl");
            if ((modifiers & 4) != 0) parts.Add("Shift");
            if ((modifiers & 1) != 0) parts.Add("Alt");
            if (AllowedKey(key)) parts.Add(((System.Windows.Forms.Keys)key).ToString());
            return string.Join(" + ", parts);
        }

        private void OnClosed(object sender, EventArgs args)
        {
            window = null;
            try
            {
                if (edited && !string.IsNullOrEmpty(path))
                {
                    var rows = new List<string>();
                    foreach (Binding binding in bindings)
                        rows.Add(binding.Modifiers.ToString(CultureInfo.InvariantCulture) + "," +
                            binding.Key.ToString(CultureInfo.InvariantCulture));
                    ShareXBridge.WritePreference(path, string.Join(Environment.NewLine, rows));
                }
            }
            catch (Exception exception) { onError(exception); }
            post(Bind);
        }

        private void Release()
        {
            foreach (Hotkey hotkey in registered) hotkey.Dispose();
            registered.Clear();
        }

        internal string ActiveShortcut
        {
            get
            {
                foreach (Binding binding in bindings)
                    if (binding.Registered) return binding.Display;
                return null;
            }
        }

        public void Dispose()
        {
            disposed = true;
            opened.Dispose();
            Release();
        }

        // DispatchProxy is already provided by ShareX's self-contained runtime. A tiny adapter lets the
        // diagnostic build use the inbox compiler while keeping the native hotkey editor's contract.
        private static Type proxyType;

        private static object CreateProxy(Type contract, Func<MethodInfo, object[], object> handler)
        {
            Type dispatch = Assembly.Load("System.Reflection.DispatchProxy")
                .GetType("System.Reflection.DispatchProxy", true);
            if (proxyType == null)
            {
                AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
                    new AssemblyName("ShareXMic.EditorAdapter"), AssemblyBuilderAccess.Run);
                TypeBuilder builder = assembly.DefineDynamicModule("EditorAdapter").DefineType(
                    "ShareXMicEditorAdapter", TypeAttributes.Public, dispatch);
                Type callback = typeof(Func<MethodInfo, object[], object>);
                FieldBuilder field = builder.DefineField("Handler", callback, FieldAttributes.Public);
                MethodBuilder method = builder.DefineMethod("Invoke",
                    MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig,
                    typeof(object), new[] { typeof(MethodInfo), typeof(object[]) });
                ILGenerator il = method.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Callvirt, callback.GetMethod("Invoke"));
                il.Emit(OpCodes.Ret);
                builder.DefineMethodOverride(method, dispatch.GetMethod("Invoke", Fields));
                proxyType = builder.CreateType();
            }
            object adapter = dispatch.GetMethod("Create", new[] { typeof(Type), typeof(Type) })
                .Invoke(null, new object[] { contract, proxyType });
            proxyType.GetField("Handler").SetValue(adapter, handler);
            return adapter;
        }
    }
}
