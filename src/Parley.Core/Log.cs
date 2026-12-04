namespace Parley.Core;

/// Диагностический лог. Текст реплик и переводов сюда не пишется — только служебные события.
/// При запуске лог обрезается до 128 КБ, если вырос больше 256 КБ (как в Parakey).
public static class Log
{
    private const long MaxBytes = 256 * 1024;
    private const int KeepBytes = 128 * 1024;
    private static readonly Lock Gate = new();

    public static void Trim()
    {
        var path = AppPaths.LogFile;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= MaxBytes) return;
            using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite);
            stream.Seek(-KeepBytes, SeekOrigin.End);
            var tail = new byte[KeepBytes];
            stream.ReadExactly(tail);
            var cut = Array.IndexOf(tail, (byte)'\n') + 1;
            stream.SetLength(0);
            stream.Write(tail, cut, tail.Length - cut);
        }
        catch (IOException) { }
    }

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.LogFile)!);
                File.AppendAllText(AppPaths.LogFile, line);
            }
            catch (IOException) { }
        }
    }
}
