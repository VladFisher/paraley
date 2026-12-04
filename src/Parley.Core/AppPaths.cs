namespace Parley.Core;

/// Все данные Parley — в %LOCALAPPDATA%\Parley. Переменная PARLEY_DATA_DIR подменяет папку (тесты, отладка).
public static class AppPaths
{
    public static string Root
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable("PARLEY_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overridden)) return overridden;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Parley");
        }
    }

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Calls => Path.Combine(Root, "Calls");
    public static string Voices => Path.Combine(Root, "voices.json");
    public static string Models => Path.Combine(Root, "Models");
    public static string LogFile => Path.Combine(Root, "Logs", "parley.log");
}
