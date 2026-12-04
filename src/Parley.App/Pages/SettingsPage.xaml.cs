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

        ShortcutButton.Content = ShortcutText();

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
        Fill(VoiceGenderBox, s.VoiceGender, (VoiceGender.Male, "Мужской"), (VoiceGender.Female, "Женский"));
        var mics = AudioDevices.Microphones();
        Fill(MicBox, s.MicrophoneId, [("", "Автоматически"), .. mics.Select(m => (m.Id, m.Name))]);
        MyVoiceSwitch.IsOn = s.MyVoice;
        MyVoiceScript.Text = $"«{MyVoiceSample.Script}»";
        UpdateMyVoice();
        UpdateVoiceHint();
        HideSwitch.IsOn = s.HideFromScreenCapture;
        SaveCallsSwitch.IsOn = s.SaveCalls;
        RememberSwitch.IsOn = s.RememberVoices;

        CableLink.NavigateUri = new Uri(VirtualCable.DownloadPage);
        var cable = VirtualCable.IsInstalled;
        CableStatus.Text = cable ? "✓ CABLE Input найден" : "Не найден";
        CableLink.Visibility = cable ? Visibility.Collapsed : Visibility.Visible;

        AutostartSwitch.IsOn = Autostart.IsEnabled;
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
        var voiceBefore = (s.VoiceEnabled, s.VoiceLanguage, s.VoiceGender, s.MicrophoneId, s.MicPassthrough, s.TalkKey, s.MyVoice);
        s.TalkKey = Selected(TalkKeyBox, s.TalkKey);
        s.Translation = Selected(ProviderBox, s.Translation);
        s.SubtitleLanguage = Selected(SubtitleLanguageBox, s.SubtitleLanguage);
        s.VoiceLanguage = Selected(VoiceLanguageBox, s.VoiceLanguage);
        s.MicPassthrough = Selected(PassthroughBox, s.MicPassthrough);
        s.VoiceEnabled = VoiceSwitch.IsOn;
        s.MyVoice = MyVoiceSwitch.IsOn;
        s.VoiceGender = Selected(VoiceGenderBox, s.VoiceGender);
        s.MicrophoneId = Selected(MicBox, s.MicrophoneId);
        s.HideFromScreenCapture = HideSwitch.IsOn;
        s.SaveCalls = SaveCallsSwitch.IsOn;
        s.RememberVoices = RememberSwitch.IsOn;
        if (s.Translation != providerBefore) UpdateProvider();
        App.SaveSettings();
        App.Session.ApplyCaptureExclusion();
        UpdateVoiceHint();
        UpdateMyVoice();
        if (voiceBefore != (s.VoiceEnabled, s.VoiceLanguage, s.VoiceGender, s.MicrophoneId, s.MicPassthrough, s.TalkKey, s.MyVoice))
        {
            App.Session.VoiceSettingsChanged();
            App.Current.UpdateTalkKey();
        }
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        try { Autostart.Set(AutostartSwitch.IsOn); }
        catch (Exception error) { Log.Write($"autostart: {error.Message}"); }
    }

    private void OnOnboarding(object sender, RoutedEventArgs e) => App.Current.OpenOnboarding();

    // ---- Мой голос ----
    private readonly MyVoiceRecorder _recorder = new();
    private readonly DispatcherTimer _recordTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private void UpdateMyVoice()
    {
        MyVoicePanel.Visibility = MyVoiceSwitch.IsOn ? Visibility.Visible : Visibility.Collapsed;
        if (_recorder.IsRecording) return;
        var sample = MyVoiceSample.Load();
        MyVoiceRecord.Content = sample is null ? "● Записать" : "● Перезаписать";
        MyVoiceDelete.Visibility = sample is null ? Visibility.Collapsed : Visibility.Visible;
        if (MyVoiceStatus.Text.Length == 0 || MyVoiceStatus.Text.StartsWith("Образец", StringComparison.Ordinal))
            MyVoiceStatus.Text = sample is null ? "Образец не записан — пока звучит обычный голос"
                : $"Образец {sample.Seconds:F1} с: «{sample.Text}»";
    }

    private async void OnMyVoiceRecord(object sender, RoutedEventArgs e)
    {
        if (!_recorder.IsRecording)
        {
            try
            {
                _recorder.Start();
            }
            catch (Exception error)
            {
                MyVoiceStatus.Text = error.Message;
                return;
            }
            MyVoiceRecord.Content = "■ Готово";
            MyVoiceDelete.Visibility = Visibility.Collapsed;
            _recordTimer.Tick -= OnRecordTick;
            _recordTimer.Tick += OnRecordTick;
            _recordTimer.Start();
            return;
        }
        _recordTimer.Stop();
        MyVoiceRecord.IsEnabled = false;
        MyVoiceWorking.IsActive = true;
        MyVoiceStatus.Text = "Распознаю образец…";
        try
        {
            var sample = await _recorder.FinishAsync();
            MyVoiceStatus.Text = $"Образец {sample.Seconds:F1} с: «{sample.Text}»";
            App.Session.Voice.ForgetVoice();
        }
        catch (Exception error)
        {
            Log.Write($"my voice: {error.GetType().Name}: {error.Message}");
            MyVoiceStatus.Text = error is InvalidOperationException ? error.Message : $"Не получилось: {error.Message}";
        }
        finally
        {
            MyVoiceRecord.IsEnabled = true;
            MyVoiceWorking.IsActive = false;
            UpdateMyVoice();
        }
    }

    private void OnRecordTick(object? sender, object e)
    {
        var seconds = _recorder.Seconds;
        MyVoiceStatus.Text = $"Запись… {seconds:F0} с — нажмите «Готово», когда прочитаете текст";
        if (seconds >= MyVoiceSample.MaxSeconds + 2) OnMyVoiceRecord(this, new RoutedEventArgs());
    }

    private void OnMyVoiceDelete(object sender, RoutedEventArgs e)
    {
        MyVoiceSample.Delete();
        MyVoiceStatus.Text = "";
        App.Session.Voice.ForgetVoice();
        UpdateMyVoice();
    }

    private void UpdateVoiceHint()
    {
        var s = App.Settings;
        var voice = VoiceCatalog.Pick(s.VoiceLanguage, s.VoiceGender);
        VoiceHint.Text = voice is null
            ? $"{s.VoiceLanguage.Title()} язык голосом пока не озвучить"
            : voice.Gender == s.VoiceGender
                ? $"Piper, {voice.Title}. Скачивается при первом использовании (~67 МБ), работает на этом компьютере"
                : $"Для этого языка есть только голос «{voice.Title}»";
        if (s.MyVoice && MyVoiceSample.Load() is not null)
            VoiceHint.Text = s.VoiceLanguage == TranslationLanguage.English
                ? "Звучит ваш голос (по образцу ниже)"
                : $"Ваш голос — только по-английски; для языка «{s.VoiceLanguage.Title()}» звучит обычный голос";
        PreviewButton.IsEnabled = voice is not null;
    }

    private async void OnPreview(object sender, RoutedEventArgs e)
    {
        PreviewButton.IsEnabled = false;
        try
        {
            await App.Session.Voice.PreviewAsync(App.Settings.VoiceLanguage, App.Settings.VoiceGender);
        }
        catch (Exception error)
        {
            VoiceHint.Text = $"Не удалось озвучить: {error.Message}";
        }
        finally
        {
            PreviewButton.IsEnabled = true;
        }
    }

    // ---- Сочетание вкл/выкл ----
    private bool _recording;

    private static string ShortcutText() => App.Settings.ToggleShortcut?.Display ?? "Не задано";

    private void OnRecordShortcut(object sender, RoutedEventArgs e)
    {
        if (_recording) return;
        _recording = true;
        App.Current.SuspendShortcut();
        ShortcutButton.Content = "Нажмите сочетание…";
        ShortcutHint.Text = "Ctrl, Alt или Win вместе с клавишей. Esc — отмена";
    }

    private void OnShortcutKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (!_recording) return;
        e.Handled = true;
        var key = e.Key;
        if (key is Windows.System.VirtualKey.Control or Windows.System.VirtualKey.Menu or Windows.System.VirtualKey.Shift
            or Windows.System.VirtualKey.LeftWindows or Windows.System.VirtualKey.RightWindows
            or Windows.System.VirtualKey.LeftControl or Windows.System.VirtualKey.RightControl
            or Windows.System.VirtualKey.LeftMenu or Windows.System.VirtualKey.RightMenu
            or Windows.System.VirtualKey.LeftShift or Windows.System.VirtualKey.RightShift) return;
        if (key == Windows.System.VirtualKey.Escape) { FinishRecording(null); return; }

        static bool Down(Windows.System.VirtualKey k) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var ctrl = Down(Windows.System.VirtualKey.Control);
        var alt = Down(Windows.System.VirtualKey.Menu);
        var shift = Down(Windows.System.VirtualKey.Shift);
        var win = Down(Windows.System.VirtualKey.LeftWindows) || Down(Windows.System.VirtualKey.RightWindows);
        if (!(ctrl || alt || win))
        {
            ShortcutHint.Text = "Нужен хотя бы Ctrl, Alt или Win";
            return;
        }
        FinishRecording(new Shortcut(ctrl, alt, shift, win, (int)key));
    }

    private void OnShortcutLostFocus(object sender, RoutedEventArgs e)
    {
        if (_recording) FinishRecording(null);
    }

    private void OnDefaultShortcut(object sender, RoutedEventArgs e) => SetShortcut(Shortcut.Default);

    private void OnClearShortcut(object sender, RoutedEventArgs e) => SetShortcut(null);

    /// null — отмена записи: возвращаем прежнее сочетание.
    private void FinishRecording(Shortcut? recorded)
    {
        _recording = false;
        if (recorded is null)
        {
            App.Current.ApplyShortcut();
            ShortcutButton.Content = ShortcutText();
            ShortcutHint.Text = "Работает из любого приложения";
            return;
        }
        SetShortcut(recorded);
    }

    private void SetShortcut(Shortcut? shortcut)
    {
        var previous = App.Settings.ToggleShortcut;
        App.Settings.ToggleShortcut = shortcut;
        if (!App.Current.ApplyShortcut())
        {
            App.Settings.ToggleShortcut = previous;
            App.Current.ApplyShortcut();
            ShortcutButton.Content = ShortcutText();
            ShortcutHint.Text = $"{shortcut?.Display} уже занято другим приложением — выберите другое";
            return;
        }
        App.SaveSettings();
        ShortcutButton.Content = ShortcutText();
        ShortcutHint.Text = shortcut is null ? "Без сочетания — включайте из значка в трее" : "Работает из любого приложения";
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
