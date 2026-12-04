using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Parley.App.Platform;
using Parley.Audio;
using Parley.Translate;
using Parley.Core;

namespace Parley.App.Pages;

/// Настройки сохраняются сразу при изменении.
public sealed partial class SettingsPage : Page
{
    private sealed record Choice<T>(T Value, string Title)
    {
        public override string ToString() => Title;
    }

    private bool _loading = true;

    public SettingsPage()
    {
        InitializeComponent();
        var s = App.Settings;

        ShortcutButton.Content = s.ToggleShortcut?.Display ?? "Не задано";

        Fill(TalkKeyBox, s.TalkKey,
            (TalkKey.RightAlt, "Правый Alt"), (TalkKey.RightCtrl, "Правый Ctrl"), (TalkKey.CopilotKey, "Клавиша Copilot"));
        Fill(ProviderBox, s.Translation,
            (TranslationProvider.OpenRouter, "OpenRouter"), (TranslationProvider.Ollama, "Ollama (локально)"));
        var languages = Enum.GetValues<TranslationLanguage>().Select(l => (l, l.Title())).ToArray();
        Fill(SubtitleLanguageBox, s.SubtitleLanguage, languages);
        Fill(VoiceLanguageBox, s.VoiceLanguage, languages);
        Fill(PassthroughBox, s.MicPassthrough,
            (MicPassthrough.Off, "Выключено"), (MicPassthrough.DuringTranslation, "Во время перевода"), (MicPassthrough.Always, "Всегда"));

        VoiceSwitch.IsOn = s.VoiceEnabled;
        HideSwitch.IsOn = s.HideFromScreenCapture;
        SaveCallsSwitch.IsOn = s.SaveCalls;
        RememberSwitch.IsOn = s.RememberVoices;

        CableLink.NavigateUri = new Uri(VirtualCable.DownloadPage);
        var cable = VirtualCable.IsInstalled;
        CableStatus.Text = cable ? "✓ CABLE Input найден" : "Не найден";
        CableLink.Visibility = cable ? Visibility.Collapsed : Visibility.Visible;

        ProxyBox.Text = s.TranslationProxy;
        BaseUrlBox.Text = s.OpenRouterBaseUrl;
        UpdateProvider();
        _loading = false;
        if (CredentialStore.Read(CredentialStore.OpenRouterKey) is { } key)
        {
            KeyBox.PlaceholderText = "сохранён — введите новый, чтобы заменить";
            _ = CheckKeyAsync(key);
        }
    }

    private async Task CheckKeyAsync(string key)
    {
        KeyStatus.Text = "Проверяю ключ…";
        try
        {
            using var http = TranslationHttp.Create(App.Settings.TranslationProxy);
            var info = await new OpenRouterClient(http, () => key, () => App.Settings.OpenRouterApi).CheckKeyAsync(key, CancellationToken.None);
            if (info is null) { KeyStatus.Text = "Ключ не подходит — проверьте его на openrouter.ai/keys"; return; }
            var balance = info.Limit is { } limit ? $", осталось ${limit - info.Usage:F2}" : "";
            KeyStatus.Text = $"Ключ работает{(info.Label.Length > 0 ? $" ({info.Label})" : "")}{balance}. Хранится в диспетчере учётных данных Windows";
        }
        catch (Exception error) when (error is HttpRequestException or TranslationException or TaskCanceledException)
        {
            KeyStatus.Text = $"Не удалось проверить ключ: {error.Message}";
        }
    }

    private async void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (key.Length == 0) return;
        CredentialStore.Write(CredentialStore.OpenRouterKey, key);
        KeyBox.Password = "";
        KeyBox.PlaceholderText = "сохранён — введите новый, чтобы заменить";
        await CheckKeyAsync(key);
    }

    private static void Fill<T>(ComboBox box, T current, params (T Value, string Title)[] items)
    {
        foreach (var (value, title) in items) box.Items.Add(new Choice<T>(value, title));
        box.SelectedItem = box.Items.OfType<Choice<T>>().FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, current));
    }

    private static T Selected<T>(ComboBox box, T fallback) => box.SelectedItem is Choice<T> c ? c.Value : fallback;

    private void UpdateProvider()
    {
        var s = App.Settings;
        var cloud = s.Translation == TranslationProvider.OpenRouter;
        KeyCard.Visibility = BaseUrlCard.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        ProviderHint.Text = cloud
            ? "Распознанный текст фраз уходит в OpenRouter; звук остаётся на компьютере"
            : "Всё на компьютере. Нужна запущенная Ollama и желательно видеокарта";
        ModelBox.Text = cloud ? s.OpenRouterModel : s.OllamaModel;
        ModelBox.PlaceholderText = cloud ? AppSettings.DefaultOpenRouterModel : "например, qwen3:8b";
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Settings;
        var providerBefore = s.Translation;
        s.TalkKey = Selected(TalkKeyBox, s.TalkKey);
        s.Translation = Selected(ProviderBox, s.Translation);
        s.SubtitleLanguage = Selected(SubtitleLanguageBox, s.SubtitleLanguage);
        s.VoiceLanguage = Selected(VoiceLanguageBox, s.VoiceLanguage);
        s.MicPassthrough = Selected(PassthroughBox, s.MicPassthrough);
        s.VoiceEnabled = VoiceSwitch.IsOn;
        s.HideFromScreenCapture = HideSwitch.IsOn;
        s.SaveCalls = SaveCallsSwitch.IsOn;
        s.RememberVoices = RememberSwitch.IsOn;
        if (s.Translation != providerBefore) UpdateProvider();
        App.SaveSettings();
        App.Session.ApplyCaptureExclusion();
    }

    private void OnTextLostFocus(object sender, RoutedEventArgs e)
    {
        var s = App.Settings;
        var changed = s.TranslationProxy != ProxyBox.Text.Trim() || s.OpenRouterBaseUrl != BaseUrlBox.Text.Trim();
        s.TranslationProxy = ProxyBox.Text.Trim();
        s.OpenRouterBaseUrl = BaseUrlBox.Text.Trim();
        App.SaveSettings();
        if (changed && CredentialStore.Read(CredentialStore.OpenRouterKey) is { } key) _ = CheckKeyAsync(key);
    }

    private void OnModelLostFocus(object sender, RoutedEventArgs e)
    {
        var s = App.Settings;
        var model = ModelBox.Text.Trim();
        if (s.Translation == TranslationProvider.OpenRouter)
            s.OpenRouterModel = model.Length == 0 ? AppSettings.DefaultOpenRouterModel : model;
        else
            s.OllamaModel = model;
        App.SaveSettings();
    }
}
