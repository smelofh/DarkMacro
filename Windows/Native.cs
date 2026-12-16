using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint Type; public InputData Data; }
        [StructLayout(LayoutKind.Explicit)]
        struct InputData { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Key; }
        [StructLayout(LayoutKind.Sequential)]
        struct Mouse { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }
        public delegate IntPtr KeyboardProc(int code, IntPtr message, IntPtr data);
        delegate bool EnumProc(IntPtr window, IntPtr arg);

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, KeyboardProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? name);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint caller, uint foreground, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FlashInfo info);

        [StructLayout(LayoutKind.Sequential)]
        struct FlashInfo { public uint Size; public IntPtr Window; public uint Flags, Count, Timeout; }

        internal static void Flash(IntPtr window)
        {
            var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = window, Flags = 3, Count = 3 };
            FlashWindowEx(ref info);
        }
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] data, int size);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr handle, string subApp, string? subList);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

        internal static void PaintWindowTree(IntPtr window) =>
            RedrawWindow(window, IntPtr.Zero, IntPtr.Zero, 0x181);

        public static Win32Exception Error() { return new Win32Exception(Marshal.GetLastWin32Error()); }

        public static void DarkTitle(IntPtr window)
        {
            int flag = 1;
            if (DwmSetWindowAttribute(window, 20, ref flag, 4) != 0) DwmSetWindowAttribute(window, 19, ref flag, 4);
            int background = System.Drawing.ColorTranslator.ToWin32(Theme.Canvas);
            int text = System.Drawing.ColorTranslator.ToWin32(Theme.Text);
            int border = System.Drawing.ColorTranslator.ToWin32(Theme.Border);
            DwmSetWindowAttribute(window, 35, ref background, 4);
            DwmSetWindowAttribute(window, 36, ref text, 4);
            DwmSetWindowAttribute(window, 34, ref border, 4);
        }

        internal static void StyleTitleBar(Form window)
        {
            window.HandleCreated += (_, _) => DarkTitle(window.Handle);
            if (window.IsHandleCreated) DarkTitle(window.Handle);
        }

        internal readonly record struct DestinationWindow(IntPtr Handle, uint ProcessId, string Title, string ProcessName)
        {
            public override string ToString() => $"{Title} — {ProcessName} (PID {ProcessId})";
        }

        public static List<DestinationWindow> FindWindows(string title, IntPtr excluded)
        {
            var matches = new List<DestinationWindow>();
            if (String.IsNullOrWhiteSpace(title)) return matches;
            var buffer = new StringBuilder(1024);
            EnumWindows((window, _) => {
                if (window == excluded || !IsWindowVisible(window)) return true;
                buffer.Clear();
                if (GetWindowText(window, buffer, buffer.Capacity) == 0) return true;
                var caption = buffer.ToString();
                if (!caption.Contains(title, StringComparison.OrdinalIgnoreCase) ||
                    GetWindowThreadProcessId(window, out uint id) == 0 || id == Environment.ProcessId) return true;
                try
                {
                    using var process = Process.GetProcessById((int)id);
                    matches.Add(new DestinationWindow(window, id, caption, process.ProcessName));
                }
                catch (ArgumentException) { } // A janela fechou durante a enumeração.
                catch (InvalidOperationException) { }
                return true;
            }, IntPtr.Zero);
            return matches;
        }

        internal static bool IsDestinationActive(DestinationWindow destination, string? expectedTitle = null)
        {
            if (GetForegroundWindow() != destination.Handle ||
                GetWindowThreadProcessId(destination.Handle, out uint pid) == 0 || pid != destination.ProcessId)
                return false;
            if (expectedTitle == null) return true;
            var title = new StringBuilder(1024);
            return GetWindowText(destination.Handle, title, title.Capacity) != 0 &&
                title.ToString().Contains(expectedTitle, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsDestinationPoint(DestinationWindow destination, System.Drawing.Point point)
        {
            return GetAncestor(WindowFromPoint(point), 2) == destination.Handle;
        }

        internal static bool IsTerminal(IntPtr window)
        {
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            if (name.ToString() is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "VirtualConsoleClass") return true;
            if (GetWindowThreadProcessId(window, out uint id) == 0) return true;
            try
            {
                using var process = Process.GetProcessById((int)id);
                return process.ProcessName.ToLowerInvariant() is "windowsterminal" or "openconsole" or "conhost" or
                    "cmd" or "pwsh" or "powershell" or "mintty" or "wezterm-gui" or "alacritty" or "conemu64";
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception) { return true; }
        }

        public static void Activate(IntPtr window)
        {
            if (IsIconic(window)) ShowWindow(window, 9);
            if (window == GetForegroundWindow() || SetForegroundWindow(window)) return;

            uint caller = GetCurrentThreadId();
            uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            if (foreground == 0 || foreground == caller || !AttachThreadInput(caller, foreground, true)) return;
            try { SetForegroundWindow(window); }
            finally { AttachThreadInput(caller, foreground, false); }
        }

        public static void Launch(string command)
        {
            if (command.Length == 0) return;
            if ((Uri.TryCreate(command, UriKind.Absolute, out var url) &&
                (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)) || System.IO.File.Exists(command))
            {
                Process.Start(new ProcessStartInfo(command) { UseShellExecute = true });
                return;
            }
            bool quoted = command[0] == '"';
            int separator = quoted ? command.IndexOf('"', 1) : command.IndexOf(' ');
            if (quoted && separator < 0) throw new ArgumentException("Caminho do programa inválido.");
            int start = quoted ? 1 : 0;
            var file = separator < 0 ? command : command.Substring(start, separator - start);
            var args = separator < 0 ? "" : command.Substring(separator + 1).TrimStart();
            Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
        }

        internal static async Task WaitForModifiers()
        {
            var elapsed = Stopwatch.StartNew();
            while (CurrentModifiers() != 0)
            {
                if (elapsed.ElapsedMilliseconds >= 1500)
                    throw new InvalidOperationException("Solte as teclas modificadoras para usar a macro.");
                await Task.Delay(15);
            }
        }

        public static void Press(Keys key, bool ctrl = false)
        {
            if (CurrentModifiers() != 0)
                throw new InvalidOperationException("Solte as teclas modificadoras para usar a macro.");
            var inputs = new List<Input>();
            bool pressCtrl = ctrl && !Down(17);
            if (pressCtrl) inputs.Add(KeyInput(Keys.ControlKey, false));
            inputs.Add(KeyInput(key, false));
            inputs.Add(KeyInput(key, true));
            if (pressCtrl) inputs.Add(KeyInput(Keys.ControlKey, true));
            Send(inputs.ToArray());
        }

        static Input KeyInput(Keys key, bool up)
        {
            return new Input { Type = 1, Data = new InputData { Key = new Keyboard {
                Key = (ushort)key, Scan = (ushort)MapVirtualKey((uint)key, 0), Flags = up ? 2u : 0u } } };
        }

        public static void Click(int x, int y)
        {
            var previous = Cursor.Position;
            var desktop = SystemInformation.VirtualScreen;
            try
            {
                Send(new[] { MouseMove(x, y, desktop),
                    new Input { Data = new InputData { Mouse = new Mouse { Flags = 2 } } },
                    new Input { Data = new InputData { Mouse = new Mouse { Flags = 4 } } },
                    MouseMove(previous.X, previous.Y, desktop) });
            }
            catch
            {
                SetCursorPos(previous.X, previous.Y);
                throw;
            }
        }

        static Input MouseMove(int x, int y, System.Drawing.Rectangle desktop) => new() {
            Data = new InputData { Mouse = new Mouse {
                X = NormalizeMouseAxis(x, desktop.Left, desktop.Width), Y = NormalizeMouseAxis(y, desktop.Top, desktop.Height),
                Flags = 0xC001
            } }
        };

        internal static int NormalizeMouseAxis(int point, int origin, int length) =>
            (int)Math.Clamp(((point - (long)origin) * 65536 + 32768) / length, 0, 65535);

        static void Send(Input[] inputs)
        {
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) != inputs.Length)
                throw new InvalidOperationException("O Windows não aceitou a entrada na janela atual.");
        }
        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
        public static int CurrentModifiers()
        {
            return (Down(18) ? 1 : 0) | (Down(17) ? 2 : 0) | (Down(16) ? 4 : 0) | (Down(91) || Down(92) ? 8 : 0);
        }
    }

    internal sealed class Hotkeys : IDisposable
    {
        sealed class Registration { public int Id; public required Shortcut Entry; }
        readonly Control window;
        readonly Action<Shortcut> execute;
        readonly Native.KeyboardProc callback;
        Dictionary<int, Registration> registered = new Dictionary<int, Registration>();
        IntPtr hook;
        int idSequence;
        bool f12Held;

        public Hotkeys(Control window, Action<Shortcut> execute)
        {
            this.window = window;
            this.execute = execute;
            callback = KeyboardHook;
        }

        public void Apply(Settings settings)
        {
            settings.Validate();
            var next = new Dictionary<int, Registration>();
            var added = new List<Registration>();
            bool needsHook = settings.Active && settings.Entries.Any(x => x.VirtualKey == (int)Keys.F12);
            bool addedHook = false;
            try
            {
                if (needsHook && hook == IntPtr.Zero)
                {
                    // RegisterHotKey reserva F12. O callback aceita somente esta tecla.
                    hook = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
                    if (hook == IntPtr.Zero) throw Native.Error();
                    addedHook = true;
                }
                if (settings.Active)
                {
                    foreach (var entry in settings.Entries)
                    {
                        int id = 0;
                        if (entry.VirtualKey != (int)Keys.F12)
                        {
                            if (registered.TryGetValue(entry.Binding, out var old)) id = old.Id;
                            else
                            {
                                id = AllocateId(added);
                                if (!Native.RegisterHotKey(window.Handle, id, (uint)entry.Modifiers | 0x4000, (uint)entry.VirtualKey))
                                    throw new InvalidOperationException(entry.Caption + " está indisponível. Escolha outra tecla ou encerre o aplicativo que a está usando.");
                                added.Add(new Registration { Id = id, Entry = entry });
                            }
                        }
                        next.Add(entry.Binding, new Registration { Id = id, Entry = entry });
                    }
                }
            }
            catch
            {
                foreach (var entry in added) Native.UnregisterHotKey(window.Handle, entry.Id);
                if (addedHook) RemoveHook();
                throw;
            }
            foreach (var pair in registered)
                if (!next.ContainsKey(pair.Key) && pair.Value.Id != 0) Native.UnregisterHotKey(window.Handle, pair.Value.Id);
            registered = next;
            if (!needsHook) RemoveHook();
        }

        int AllocateId(List<Registration> added)
        {
            for (int attempt = 0; attempt < 0xBFFF; attempt++)
            {
                idSequence = idSequence % 0xBFFF + 1;
                if (!registered.Values.Any(x => x.Id == idSequence) && !added.Any(x => x.Id == idSequence)) return idSequence;
            }
            throw new InvalidOperationException("Limite de macros atingido.");
        }

        public void Handle(int id)
        {
            var record = registered.Values.FirstOrDefault(x => x.Id == id);
            if (record != null) Queue(record);
        }

        void Queue(Registration record)
        {
            if (window.IsDisposed || !window.IsHandleCreated) return;
            window.BeginInvoke(new Action(() => {
                if (registered.TryGetValue(record.Entry.Binding, out var current) && ReferenceEquals(current.Entry, record.Entry))
                    execute(current.Entry);
            }));
        }

        IntPtr KeyboardHook(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && Marshal.ReadInt32(data) == (int)Keys.F12)
            {
                int value = message.ToInt32();
                if (value == 0x101 || value == 0x105)
                {
                    if (f12Held) { f12Held = false; return new IntPtr(1); }
                }
                else if (value == 0x100 || value == 0x104)
                {
                    if (f12Held) return new IntPtr(1);
                    if (registered.TryGetValue((Native.CurrentModifiers() << 16) | (int)Keys.F12, out var record))
                    {
                        f12Held = true;
                        Queue(record);
                        return new IntPtr(1);
                    }
                }
            }
            return Native.CallNextHookEx(hook, code, message, data);
        }

        void RemoveHook()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            f12Held = false;
        }

        public void Dispose()
        {
            foreach (var record in registered.Values)
                if (record.Id != 0) Native.UnregisterHotKey(window.Handle, record.Id);
            registered.Clear();
            RemoveHook();
        }

        internal void HandleDestroyed()
        {
            registered.Clear();
            RemoveHook();
        }
    }
}
