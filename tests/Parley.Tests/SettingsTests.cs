using Parley.Core;

namespace Parley.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "parley-tests-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsTests() => Environment.SetEnvironmentVariable("PARLEY_DATA_DIR", _dir);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PARLEY_DATA_DIR", null);
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void DefaultsMatchThePlan()
    {
        var s = AppSettings.Load(SettingsPath);
        Assert.Equal(TranslationProvider.OpenRouter, s.Translation);
        Assert.Equal(TalkKey.RightAlt, s.TalkKey);
        Assert.Equal("Ctrl+Alt+T", s.ToggleShortcut?.Display);
        Assert.Equal(TranslationLanguage.Russian, s.SubtitleLanguage);
        Assert.Equal(TranslationLanguage.English, s.VoiceLanguage);
    }

    [Fact]
    public void SaveAndLoadRoundTrip()
    {
        var s = new AppSettings
        {
            Translation = TranslationProvider.Ollama,
            OllamaModel = "qwen3:8b",
            SubtitleLanguage = TranslationLanguage.German,
            ToggleShortcut = null,
        };
        s.Save(SettingsPath);

        var loaded = AppSettings.Load(SettingsPath);
        Assert.Equal(TranslationProvider.Ollama, loaded.Translation);
        Assert.Equal("qwen3:8b", loaded.OllamaModel);
        Assert.Equal(TranslationLanguage.German, loaded.SubtitleLanguage);
        Assert.Null(loaded.ToggleShortcut);
        Assert.Contains("\"Ollama\"", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void BrokenFileFallsBackToDefaultsAndKeepsACopy()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");

        var loaded = AppSettings.Load(SettingsPath);
        Assert.Equal(TranslationProvider.OpenRouter, loaded.Translation);
        Assert.True(File.Exists(SettingsPath + ".broken"));
    }

    [Fact]
    public void TranscriptUsesNamesAndTranslation()
    {
        var start = new DateTimeOffset(2026, 12, 4, 10, 2, 14, TimeSpan.Zero);
        var call = new CallRecord
        {
            Started = start,
            Names = { [1] = "Джон" },
            Lines =
            {
                new(start, 1, false, "Fine with me.", "Меня устраивает."),
                new(start.AddSeconds(5), 2, false, "Great.", null),
                new(start.AddSeconds(9), null, true, "Хорошо.", "Okay."),
            },
        };

        Assert.Equal(new[] { "Джон", "Собеседник 2" }, call.Participants);
        Assert.Equal(
            "[10:02:14] Джон: Fine with me.\n    → Меня устраивает.\n[10:02:19] Собеседник 2: Great.\n[10:02:23] Вы: Хорошо.\n    → Okay.",
            call.Transcript(withTranslation: true));
    }
}

public class OpenRouterApiTests
{
    [Theory]
    [InlineData("", "https://openrouter.ai/api/v1/")]
    [InlineData("not a url", "https://openrouter.ai/api/v1/")]
    [InlineData("http://proxy.example:8787/api/v1", "http://proxy.example:8787/api/v1/")]
    [InlineData("http://proxy.example:8787/api/v1/", "http://proxy.example:8787/api/v1/")]
    public void BaseUrlEndsWithSlash(string configured, string expected) =>
        Assert.Equal(expected, new AppSettings { OpenRouterBaseUrl = configured }.OpenRouterApi.ToString());

    [Fact]
    public void ChatPathJoinsUnderApi() =>
        Assert.Equal("http://p:8787/api/v1/chat/completions",
            new Uri(new AppSettings { OpenRouterBaseUrl = "http://p:8787/api/v1" }.OpenRouterApi, "chat/completions").ToString());
}

public class ShortcutTests
{
    [Theory]
    [InlineData(true, true, false, false, 'T', "Ctrl+Alt+T")]
    [InlineData(true, false, true, false, 0x71, "Ctrl+Shift+F2")]
    [InlineData(false, false, false, true, 0x20, "Win+Пробел")]
    [InlineData(true, true, false, false, 0xBF, "Ctrl+Alt+/")]
    public void Display(bool ctrl, bool alt, bool shift, bool win, int key, string expected) =>
        Assert.Equal(expected, new Shortcut(ctrl, alt, shift, win, key).Display);

    [Fact]
    public void BoundsRoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "parley-bounds-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        new AppSettings { SubtitlesBounds = new WindowBounds(100, 200, 1200, 300) }.Save(path);
        Assert.Equal(new WindowBounds(100, 200, 1200, 300), AppSettings.Load(path).SubtitlesBounds);
        Directory.Delete(dir, true);
    }
}
