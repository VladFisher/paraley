using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Parley.App.Subtitles;

/// Плашка вверху экрана на секунду: «Синхронный перевод включён / выключен». Не забирает фокус.
public sealed class TogglePill
{
    private Window? _window;
    private TextBlock? _text;
    private Ellipse? _dot;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(1300) };

    public TogglePill() => _hide.Tick += (_, _) => { _hide.Stop(); _window?.AppWindow.Hide(); };

    public void Show(bool on)
    {
        if (_window is null) Create();
        _text!.Text = on ? "Синхронный перевод включён" : "Синхронный перевод выключен";
        _dot!.Fill = new SolidColorBrush(on ? Windows.UI.Color.FromArgb(255, 0x6C, 0xCB, 0x5F) : Windows.UI.Color.FromArgb(255, 0x8A, 0x8A, 0x8A));
        Place();
        _window!.AppWindow.Show(activateWindow: false);
        _hide.Stop();
        _hide.Start();
    }

    public void Close()
    {
        _hide.Stop();
        _window?.Close();
    }

    private void Create()
    {
        _dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        _text = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(_dot);
        row.Children.Add(_text);
        var root = new Grid
        {
            RequestedTheme = ElementTheme.Dark,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xF0, 0x1E, 0x20, 0x24)),
            Padding = new Thickness(18, 0, 18, 0),
            Children = { row },
        };
        _window = new Window { Content = root, Title = "Parley" };
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
        presenter.IsResizable = false;
        presenter.IsMinimizable = false;
        presenter.IsMaximizable = false;
        presenter.IsAlwaysOnTop = true;
        _window.AppWindow.SetPresenter(presenter);
        _window.AppWindow.IsShownInSwitchers = false;

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        var corner = DWMWCP_ROUND; // Windows 11 скругляет; Windows 10 атрибут молча игнорирует
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        var noBorder = DWMWA_COLOR_NONE; // без светлой рамки, которую Windows 11 рисует у скруглённых окон
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    /// Вверху по центру того экрана, где курсор.
    private void Place()
    {
        GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Primary).WorkArea;
        var scale = (double)GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window)) / 96;
        int width = (int)(290 * scale), height = (int)(40 * scale);
        _window!.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            area.X + (area.Width - width) / 2, area.Y + (int)(16 * scale), width, height));
    }

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2, DWMWA_BORDER_COLOR = 34, GWL_EXSTYLE = -20;
    private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    private const long WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern long SetWindowLongPtr(IntPtr hwnd, int index, long value);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
}
