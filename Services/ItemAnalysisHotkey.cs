using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace Poe2BuildSync.Services;

internal sealed class ItemAnalysisHotkey(Dispatcher dispatcher,
    Func<IntPtr, bool> acceptsShortcut, Action<IntPtr> analyze,
    Action<IntPtr> openDashboard, Action<IntPtr> openCrafting) : IDisposable
{
    public const string Shortcut = "Ctrl+Shift+D";
    public const string DashboardShortcut = "F11";
    private const ushort ShortcutKey = 'D';
    private const ushort DashboardKey = 0x7A; // VK_F11
    private const ushort CraftingKey = 0x79; // VK_F10
    private const int LowLevelKeyboardHook = 13;
    private const ushort Control = 0x11;
    private const ushort Shift = 0x10;
    private KeyboardHook? _hookCallback;
    private IntPtr _hook;
    private ShortcutState _keys = new();
    public int RegistrationError { get; private set; }

    public bool Register()
    {
        if (_hook != IntPtr.Zero) return true;
        _keys = new ShortcutState();
        foreach (var key in ShortcutState.RelevantKeys)
            if (IsDown(key)) _keys.Handle(key, released: false, _ => false);

        _hookCallback = HandleKeyboard;
        _hook = SetWindowsHookEx(LowLevelKeyboardHook, _hookCallback, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            RegistrationError = Marshal.GetLastWin32Error();
            _hookCallback = null;
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        if (!UnhookWindowsHookEx(_hook)) return;
        _hook = IntPtr.Zero;
        _hookCallback = null;
    }

    private IntPtr HandleKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code == 0)
        {
            var input = Marshal.PtrToStructure<KeyboardHookData>(data);
            const uint injected = 0x10;
            const uint keyUp = 0x80;
            if ((input.Flags & injected) == 0 &&
                _keys.Handle((int)input.Key, (input.Flags & keyUp) != 0, QueueShortcut))
                return new IntPtr(1);
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private bool QueueShortcut(int key)
    {
        var foreground = GetForegroundWindow();
        if (!acceptsShortcut(foreground)) return false;

        // Keep clipboard work and UI updates out of the system hook.
        var action = key switch { CraftingKey => openCrafting, DashboardKey => openDashboard, _ => analyze };
        dispatcher.BeginInvoke(() => action(foreground));
        return true;
    }

    internal sealed class ShortcutState
    {
        private const int LeftShift = 0xA0, RightShift = 0xA1, LeftControl = 0xA2, RightControl = 0xA3;
        private const int LeftAlt = 0xA4, RightAlt = 0xA5, LeftWin = 0x5B, RightWin = 0x5C;
        internal static readonly int[] RelevantKeys =
            [LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt, LeftWin, RightWin, ShortcutKey, DashboardKey, CraftingKey];

        private readonly HashSet<int> _heldModifiers = [];
        private readonly HashSet<int> _heldShortcuts = [];
        private readonly HashSet<int> _consumedShortcuts = [];

        internal bool Handle(int key, bool released, Func<int, bool> trigger)
        {
            if (key is not (ShortcutKey or DashboardKey or CraftingKey))
            {
                if (Array.IndexOf(RelevantKeys, key) < 0) return false;
                if (released) _heldModifiers.Remove(key);
                else _heldModifiers.Add(key);
                return false;
            }

            if (released)
            {
                _heldShortcuts.Remove(key);
                return _consumedShortcuts.Remove(key);
            }

            // Repeat events and the release follow the decision made for the initial press,
            // even if the shortcut brings the overlay into focus or Ctrl is released first.
            if (!_heldShortcuts.Add(key)) return _consumedShortcuts.Contains(key);
            if (key is DashboardKey or CraftingKey)
                return _heldModifiers.Count == 0 && trigger(key) && _consumedShortcuts.Add(key);
            var ctrl = _heldModifiers.Contains(LeftControl) || _heldModifiers.Contains(RightControl);
            var shift = _heldModifiers.Contains(LeftShift) || _heldModifiers.Contains(RightShift);
            var otherModifier = _heldModifiers.Contains(LeftAlt) || _heldModifiers.Contains(RightAlt) ||
                                _heldModifiers.Contains(LeftWin) || _heldModifiers.Contains(RightWin);
            return ctrl && shift && !otherModifier && trigger(key) && _consumedShortcuts.Add(key);
        }
    }

    public static bool IsGameWindow(IntPtr window) =>
        window != IntPtr.Zero && (HasGameTitle(window) || HasGameExecutable(window, requireGameFolder: true));

    private static bool HasGameTitle(IntPtr window)
    {
        var title = new StringBuilder(64);
        GetWindowText(window, title, title.Capacity);
        return title.ToString().Equals("Path of Exile 2", StringComparison.OrdinalIgnoreCase);
    }

    // Only resolve background windows after an explicit shortcut, outside the keyboard hook.
    // Prefer the game that opened this overlay. A desktop-launched overlay must have a
    // single visible, verified PoE2 client. Never guess between two running games.
    internal static IntPtr FindGameWindow(IntPtr anchor)
    {
        static bool Usable(IntPtr window) => IsWindowVisible(window) && !IsIconic(window) &&
            HasGameExecutable(window, requireGameFolder: !HasGameTitle(window));

        return ResolveGameWindow(anchor, Usable, () =>
        {
            var windows = new List<IntPtr>();
            if (!EnumWindows((window, _) =>
                {
                    if (HasGameTitle(window)) windows.Add(window);
                    return true;
                }, IntPtr.Zero)) return [];
            return windows;
        });
    }

    internal static IntPtr ResolveGameWindow(IntPtr anchor, Func<IntPtr, bool> usable,
        Func<IEnumerable<IntPtr>> candidates)
    {
        if (anchor != IntPtr.Zero && usable(anchor)) return anchor;
        var matches = candidates().Where(usable).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : IntPtr.Zero;
    }

    private static bool HasGameExecutable(IntPtr window, bool requireGameFolder)
    {
        // Steam uses the same executable name for both games.
        if (GetWindowThreadProcessId(window, out var processId) == 0) return false;
        const uint queryLimitedInformation = 0x1000;
        using var process = OpenProcess(queryLimitedInformation, false, processId);
        if (process.IsInvalid) return false;
        var executable = new StringBuilder(32768);
        var length = executable.Capacity;
        if (!QueryFullProcessImageName(process, 0, executable, ref length)) return false;
        var path = executable.ToString();
        return Path.GetFileName(path).StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase) &&
               (!requireGameFolder || path.Split(Path.DirectorySeparatorChar).Any(part =>
                   part.Equals("Path of Exile 2", StringComparison.OrdinalIgnoreCase)));
    }

    public static bool IsForeground(IntPtr window) => GetForegroundWindow() == window;

    internal static async Task<bool> FocusGameAsync(IntPtr overlay, IntPtr game, CancellationToken token)
    {
        if (game == IntPtr.Zero || !IsForeground(overlay)) return false;
        // Activation can complete after SetForegroundWindow returns. Never take focus
        // back from a different application if the player switches away meanwhile.
        SetForegroundWindow(game);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var current = GetForegroundWindow();
            if (current == game) return true;
            if (current != IntPtr.Zero && current != overlay) return false;
            await Task.Delay(20, token);
        }
        return IsForeground(game);
    }

    public static async Task<string?> CopyItemTextAsync(IntPtr window, CancellationToken cancellationToken)
    {
        // Release the shortcut modifiers before sending the in-game copy command.
        var timer = Stopwatch.StartNew();
        while (IsDown(Control) || IsDown(Shift))
        {
            if (timer.ElapsedMilliseconds >= 1500 || !IsForeground(window)) return null;
            await Task.Delay(20, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!IsGameWindow(window) || !IsForeground(window)) return null;
        var previousClipboard = GetClipboardSequenceNumber();
        var keys = new[] { KeyInput(Control), KeyInput('C'), KeyInput('C', up: true), KeyInput(Control, up: true) };
        if (SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) != keys.Length) return null;

        timer.Restart();
        while (timer.ElapsedMilliseconds < 800 && IsForeground(window))
        {
            await Task.Delay(25, cancellationToken);
            if (GetClipboardSequenceNumber() == previousClipboard || !IsForeground(window)) continue;
            try
            {
                // Checking the sequence number doesn't read clipboard content. Read the text
                // only once per shortcut, even when it is missing, unrecognized, or locked.
                    return System.Windows.Clipboard.GetText();
            }
            catch (ExternalException)
            {
                return null;
            }
        }
        return null;
    }

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static Input KeyInput(ushort key, bool up = false) => new()
    {
        Type = 1, // INPUT_KEYBOARD
        Data = new InputData { Keyboard = new KeyboardInput { Key = key, Flags = up ? 2u : 0u } }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse; // Keeps the Win32 union correctly sized on x86 and x64.
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    private delegate IntPtr KeyboardHook(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookData
    {
        public uint Key;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int type, KeyboardHook callback, IntPtr module, uint threadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? moduleName);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder title, int maxCount);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int inputSize);
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref int length);
}
