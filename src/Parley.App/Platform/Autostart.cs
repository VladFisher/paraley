using Microsoft.Win32;

namespace Parley.App.Platform;

/// «Запускать вместе с Windows»: запись в HKCU\…\Run. Путь — к постоянному Parley.exe установки
/// (Velopack кладёт версии в current\, а в корне — запускалку, которая переживает обновления).
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Parley";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled) key.SetValue(Name, $"\"{LauncherPath}\"");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }

    private static string LauncherPath
    {
        get
        {
            var exe = Environment.ProcessPath ?? "";
            var dir = Path.GetDirectoryName(exe) ?? "";
            if (Path.GetFileName(dir).Equals("current", StringComparison.OrdinalIgnoreCase))
            {
                var root = Path.Combine(Path.GetDirectoryName(dir)!, Path.GetFileName(exe));
                if (File.Exists(root)) return root;
            }
            return exe;
        }
    }
}
