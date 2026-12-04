using System.Text.Json;
using System.Text.Json.Serialization;

namespace Parley.Core;

public enum TranslationProvider { OpenRouter, Ollama }

/// Мой микрофон в виртуальный кабель без клавиши.
public enum MicPassthrough { Off, DuringTranslation, Always }

/// Клавиша «говорю собеседнику»: удерживается, пока вы говорите.
public enum TalkKey { RightAlt, RightCtrl, CopilotKey }

/// Сочетание вкл/выкл синхронного перевода. Key — виртуальный код клавиши Windows (VK_*).
public sealed record Shortcut(bool Ctrl, bool Alt, bool Shift, bool Win, int Key)
{
    public static readonly Shortcut Default = new(Ctrl: true, Alt: true, Shift: false, Win: false, Key: 'T');

    public string Display
    {
        get
        {
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(Key is >= 'A' and <= 'Z' or >= '0' and <= '9' ? ((char)Key).ToString() : $"0x{Key:X2}");
            return string.Join("+", parts);
        }
    }
}

public sealed class AppSettings
{
    public const string DefaultOpenRouterModel = "google/gemini-2.5-flash-lite";
    public const string DefaultOllamaUrl = "http://localhost:11434";

    /// null — сочетание снято.
    public Shortcut? ToggleShortcut { get; set; } = Shortcut.Default;
    public TalkKey TalkKey { get; set; } = TalkKey.RightAlt;

    public TranslationProvider Translation { get; set; } = TranslationProvider.OpenRouter;
    public string OpenRouterModel { get; set; } = DefaultOpenRouterModel;
    /// Свой сервер, совместимый с OpenRouter (например, openrouter-proxy за границей). Пусто — openrouter.ai.
    public string OpenRouterBaseUrl { get; set; } = "";
    /// Прокси только для запросов перевода: http://host:port или socks5://host:port. Пусто — системный прокси Windows.
    public string TranslationProxy { get; set; } = "";
    public string OllamaUrl { get; set; } = DefaultOllamaUrl;
    public string OllamaModel { get; set; } = "";

    public TranslationLanguage SubtitleLanguage { get; set; } = TranslationLanguage.Russian;

    public bool VoiceEnabled { get; set; } = true;
    public TranslationLanguage VoiceLanguage { get; set; } = TranslationLanguage.English;
    public string Voice { get; set; } = "male-1";
    public MicPassthrough MicPassthrough { get; set; } = MicPassthrough.DuringTranslation;

    public bool HideFromScreenCapture { get; set; } = true;
    public bool SaveCalls { get; set; } = true;
    public bool RememberVoices { get; set; } = true;

    /// Адрес API с «/» на конце — так к нему правильно приклеиваются относительные пути.
    public Uri OpenRouterApi
    {
        get
        {
            var text = OpenRouterBaseUrl.Trim();
            if (text.Length == 0 || !Uri.TryCreate(text, UriKind.Absolute, out _)) return new Uri("https://openrouter.ai/api/v1/");
            return new Uri(text.EndsWith('/') ? text : text + "/");
        }
    }

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// Нет файла или он испорчен — настройки по умолчанию; испорченный файл не перезаписываем молча.
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new AppSettings();
        }
        catch (Exception error) when (error is JsonException or IOException)
        {
            Log.Write($"settings: {error.GetType().Name}, using defaults");
            var backup = path + ".broken";
            try { File.Copy(path, backup, overwrite: true); } catch (IOException) { }
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }
}
