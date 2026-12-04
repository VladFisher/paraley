using System.Runtime.InteropServices;
using Parley.Core;

namespace Parley.App.Platform;

/// Системное сочетание (RegisterHotKey) на невидимом окне сообщений.
/// Создаётся в потоке интерфейса: WM_HOTKEY приходит туда же, через цикл сообщений WinUI.
public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x5041; // "PA"
    private const uint WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly Action _pressed;
    private readonly WndProc _wndProc; // держим ссылку, иначе делегат соберёт GC
    private readonly IntPtr _hwnd;
    private bool _registered;

    public GlobalHotkey(Action pressed)
    {
        _pressed = pressed;
        _wndProc = Handle;
        var className = "ParleyHotkeyWindow";
        var windowClass = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = className,
        };
        RegisterClassEx(ref windowClass);
        _hwnd = CreateWindowEx(0, className, "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, windowClass.hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) Log.Write($"hotkey: window failed, error {Marshal.GetLastWin32Error()}");
    }

    /// null — снять сочетание. false — сочетание занято другим приложением.
    public bool Register(Shortcut? shortcut)
    {
        if (_registered) { UnregisterHotKey(_hwnd, HotkeyId); _registered = false; }
        if (shortcut is null || _hwnd == IntPtr.Zero) return shortcut is null;

        var modifiers = MOD_NOREPEAT
            | (shortcut.Ctrl ? MOD_CONTROL : 0) | (shortcut.Alt ? MOD_ALT : 0)
            | (shortcut.Shift ? MOD_SHIFT : 0) | (shortcut.Win ? MOD_WIN : 0);
        _registered = RegisterHotKey(_hwnd, HotkeyId, modifiers, (uint)shortcut.Key);
        Log.Write(_registered ? $"hotkey: {shortcut.Display}" : $"hotkey: {shortcut.Display} busy, error {Marshal.GetLastWin32Error()}");
        return _registered;
    }

    private IntPtr Handle(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WM_HOTKEY && wParam == HotkeyId) { _pressed(); return IntPtr.Zero; }
        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_registered) UnregisterHotKey(_hwnd, HotkeyId);
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize, style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX windowClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
