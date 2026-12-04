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
            parts.Add(KeyName(Key));
            return string.Join("+", parts);
        }
    }

    public static string KeyName(int key) => key switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        0x20 => "Пробел",
        0x2D => "Insert",
        0x2E => "Delete",
        0x24 => "Home",
        0x23 => "End",
        0x21 => "PageUp",
        0x22 => "PageDown",
        >= 0x60 and <= 0x69 => $"Num{key - 0x60}",
        0xC0 => "`",
        0xBD => "-",
        0xBB => "=",
        0xDB => "[",
        0xDD => "]",
        0xBA => ";",
        0xDE => "'",
        0xBC => ",",
        0xBE => ".",
        0xBF => "/",
        0xDC => "\\",
        _ => $"0x{key:X2}",
    };
}

/// Место и размер окна в физических пикселях.
public sealed record WindowBounds(int X, int Y, int Width, int Height);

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
    public VoiceGender VoiceGender { get; set; } = VoiceGender.Male;
    /// Говорить моим голосом (Pocket TTS по образцу; только английский — иначе обычный голос).
    public bool MyVoice { get; set; }
    /// Микрофон для «говорю» и для микрофона в кабель; пусто — выбрать самому (не CABLE Output).
    public string MicrophoneId { get; set; } = "";
    public MicPassthrough MicPassthrough { get; set; } = MicPassthrough.DuringTranslation;

    public bool HideFromScreenCapture { get; set; } = true;
    public WindowBounds? SubtitlesBounds { get; set; }
    /// Мастер первого запуска пройден.
    public bool OnboardingDone { get; set; }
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
