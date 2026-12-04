using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace Parley.App.Platform;

public static class WindowSizing
{
    /// Размер в логических пикселях (как в макетах): AppWindow.Resize ждёт физические, а экран может быть с масштабом 150%.
    public static void ResizeLogical(Window window, int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(window)) / 96.0;
        window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(width * scale), (int)(height * scale)));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
