using System.Runtime.InteropServices;
using Parley.Core;

namespace Parley.App.Platform;

/// Клавиша «говорю собеседнику» (правый Alt по умолчанию) через WH_KEYBOARD_LL. Проверено на этапе 0.
/// Пока включено: нажатие придерживаем и в систему не отдаём. Если, пока клавиша нажата, пришла другая клавиша —
/// это сочетание (Alt+Tab, AltGr+буква): отдаём системе клавишу-модификатор и пропускаем нажатие. Отпущена
/// в одиночку — это реплика (или короткое нажатие «стоп»), в систему ничего не уходит, меню окна не открывается.
/// Хук ставится в потоке интерфейса; события приходят туда же.
public sealed class TalkKeyHook : IDisposable
{
    public const int ShortTapMs = 250;

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x1;
    private const int VK_LCONTROL = 0xA2;
    private static readonly IntPtr Marker = new(0x50524C59); // «PRLY» — наши программные нажатия

    private enum State { Idle, Held, Combo }

    private readonly HookProc _proc;
    private readonly IntPtr _hook;
    private State _state;
    private DateTime _down;

    /// Клавиша нажата — начать запись.
    public event Action? Pressed;
    /// Клавиша отпущена; аргумент — сколько держали, мс. Короче ShortTapMs — это «стоп».
    public event Action<double>? Released;
    /// Пока клавиша была нажата, нажали другую: это сочетание, запись отменить.
    public event Action? Cancelled;

    /// Перехват включён: перевод идёт и озвучка вашей речи включена.
    public bool Enabled { get; set; }
    public TalkKey Key { get; set; } = TalkKey.RightAlt;

    public TalkKeyHook()
    {
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) Log.Write($"talk key: hook failed, error {Marshal.GetLastWin32Error()}");
    }

    private int VirtualKey => Key switch
    {
        TalkKey.RightCtrl => 0xA3,
        TalkKey.CopilotKey => 0x86, // F23: клавиша Copilot шлёт Win+Shift+F23
        _ => 0xA5,                  // VK_RMENU
    };

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        if (k.extra == Marker || !Enabled && _state == State.Idle) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        var down = (int)wParam is WM_KEYDOWN or WM_SYSKEYDOWN;

        // Свои программные нажатия отсеяны по метке выше; чужие (AutoHotkey, удалённый рабочий стол) — как настоящие.
        if (k.vkCode == VirtualKey)
        {
            if (down)
            {
                if (_state == State.Idle)
                {
                    _state = State.Held;
                    _down = DateTime.Now;
                    Pressed?.Invoke();
                }
                // Повторы автоповтора, пока держат, тоже глотаем.
                return _state == State.Held ? 1 : CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            }
            var was = _state;
            _state = State.Idle;
            if (was == State.Combo) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            Released?.Invoke((DateTime.Now - _down).TotalMilliseconds);
            return 1;
        }

        // Фальшивый левый Ctrl от AltGr приходит перед правым Alt — его не считаем сочетанием.
        if (down && _state == State.Held && k.vkCode != VK_LCONTROL)
        {
            _state = State.Combo;
            SendKey((ushort)VirtualKey);
            Cancelled?.Invoke();
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private static void SendKey(ushort vk)
    {
        var input = new INPUT { type = 1, ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_EXTENDEDKEY, dwExtraInfo = Marker } };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public KEYBDINPUT ki; public long pad; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
