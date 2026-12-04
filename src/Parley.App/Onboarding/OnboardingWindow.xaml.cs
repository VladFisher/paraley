using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Parley.App.Platform;
using Parley.Audio;
using Parley.Core;
using Parley.Speech;
using Parley.Translate;

namespace Parley.App.Onboarding;

/// Мастер первого запуска: модели (качаются в фоне), VB-CABLE, перевод, «как пользоваться».
public sealed partial class OnboardingWindow : Window
{
    private int _step = 1;
    private bool _modelsReady;
    private readonly DispatcherTimer _cablePoll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly CancellationTokenSource _closing = new();

    public OnboardingWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "parley.ico"));
        SystemBackdrop = MicaController.IsSupported() ? new MicaBackdrop() : new DesktopAcrylicBackdrop();
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        WindowSizing.ResizeLogical(this, 860, 600);

        var s = App.Settings;
        ProviderChoice.SelectedIndex = s.Translation == TranslationProvider.OpenRouter ? 0 : 1;
        ProxyBox.Text = s.TranslationProxy;
        OllamaUrlBox.Text = s.OllamaUrl;
        OllamaModelBox.Text = s.OllamaModel;
        if (CredentialStore.Read(CredentialStore.OpenRouterKey) is not null) KeyStatus.Text = "Ключ уже сохранён — можно ввести новый";
        AutostartBox.IsChecked = true;

        _cablePoll.Tick += (_, _) => UpdateCable();
        Closed += (_, _) => { _cablePoll.Stop(); _closing.Cancel(); };
        Show(1);
        _ = DownloadModelsAsync();
    }

    // ---- шаги ----

    private void Show(int step)
    {
        _step = step;
        var pages = new UIElement[] { Page1, Page2, Page3, Page4 };
        for (var i = 0; i < pages.Length; i++) pages[i].Visibility = i + 1 == step ? Visibility.Visible : Visibility.Collapsed;

        var rows = new[] { (Step1, Mark1, Num1), (Step2, Mark2, Num2), (Step3, Mark3, Num3), (Step4, Mark4, Num4) };
        for (var i = 0; i < rows.Length; i++)
        {
            var (row, mark, num) = rows[i];
            var n = i + 1;
            row.Background = n == step ? (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var done = n < step;
            mark.Background = done ? (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            mark.BorderBrush = (Brush)Application.Current.Resources[n == step ? "AccentFillColorDefaultBrush" : done ? "SystemFillColorSuccessBrush" : "TextFillColorTertiaryBrush"];
            num.Text = done ? "✓" : n.ToString();
        }

        BackButton.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = step == 4 ? "Начать" : "Далее";
        if (step == 2) { UpdateCable(); _cablePoll.Start(); } else _cablePoll.Stop();
        if (step == 4) ReadyModels.Text = _modelsReady ? "Модели скачаны." : $"Модели ещё скачиваются ({ModelsStatus.Text.TrimEnd('…', '.')}) — перевод заработает, как только они будут готовы.";
    }

    private void OnBack(object sender, RoutedEventArgs e) => Show(Math.Max(1, _step - 1));

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_step == 3) SaveTranslation();
        if (_step < 4) { Show(_step + 1); return; }
        Finish();
    }

    private void Finish()
    {
        try { Autostart.Set(AutostartBox.IsChecked == true); }
        catch (Exception error) { Log.Write($"autostart: {error.Message}"); }
        App.Settings.OnboardingDone = true;
        App.SaveSettings();
        Log.Write("onboarding: done");
        Close();
    }

    // ---- 1. модели ----

    private async Task DownloadModelsAsync()
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Parley/0.1");
        try
        {
            await ModelStore.EnsureAsync(AppPaths.Models, http, Progress, _closing.Token);
            if (VoiceCatalog.Pick(App.Settings.VoiceLanguage, App.Settings.VoiceGender) is { } voice)
                await ModelStore.EnsureVoiceAsync(AppPaths.Models, voice.Id, http, Progress, _closing.Token);
            DispatcherQueue.TryEnqueue(() =>
            {
                _modelsReady = true;
                ModelsStatus.Text = "✓ Модели скачаны";
                ModelsProgress.IsIndeterminate = false;
                ModelsProgress.Value = 100;
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            Log.Write($"onboarding: models failed {error.GetType().Name}: {error.Message}");
            DispatcherQueue.TryEnqueue(() =>
            {
                ModelsStatus.Text = $"Не удалось скачать модели: {error.Message}. Parley попробует снова при включении перевода.";
                ModelsProgress.ShowError = true;
            });
        }
    }

    private void Progress(string status) => DispatcherQueue.TryEnqueue(() =>
    {
        ModelsStatus.Text = status;
        var percent = status.LastIndexOf('%') is var p and > 0 && int.TryParse(status[(status.LastIndexOf(' ', p) + 1)..p], out var value) ? value : -1;
        ModelsProgress.IsIndeterminate = percent < 0;
        if (percent >= 0) ModelsProgress.Value = percent;
    });

    // ---- 2. VB-CABLE ----

    private void UpdateCable()
    {
        var installed = VirtualCable.IsInstalled;
        CableMissing.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        CableFound.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        SkipButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;

        var cableIsDefault = installed && DefaultDevices.DefaultMicrophoneIsCable();
        DefaultMicCard.Visibility = cableIsDefault || RestoreMicStatus.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (cableIsDefault && RealMicBox.Items.Count == 0)
        {
            foreach (var mic in AudioDevices.Microphones())
                RealMicBox.Items.Add(new ComboBoxItem { Content = mic.Name, Tag = mic.Id });
            RealMicBox.SelectedIndex = RealMicBox.Items.Count > 0 ? 0 : -1;
            var preferred = RealMicBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => !((string)i.Content).Contains("Steam"));
            if (preferred is not null) RealMicBox.SelectedItem = preferred;
            RestoreMicButton.IsEnabled = RealMicBox.Items.Count > 0;
        }
    }

    private void OnRestoreMic(object sender, RoutedEventArgs e)
    {
        if (RealMicBox.SelectedItem is not ComboBoxItem { Tag: string id, Content: string name }) return;
        var ok = DefaultDevices.SetDefaultMicrophone(id);
        RestoreMicStatus.Text = ok ? $"✓ Микрофон по умолчанию — «{name}»" : "Не получилось — выберите микрофон вручную: Параметры → Система → Звук → Ввод.";
        if (ok && string.IsNullOrEmpty(App.Settings.MicrophoneId))
        {
            App.Settings.MicrophoneId = id;
            App.SaveSettings();
        }
        Log.Write($"onboarding: default microphone restored {ok}");
    }

    // ---- 3. перевод ----

    private void OnProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        var cloud = ProviderChoice.SelectedIndex == 0;
        OpenRouterPanel.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        OllamaPanel.Visibility = cloud ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnCheckKey(object sender, RoutedEventArgs e)
    {
        SaveTranslation();
        var key = CredentialStore.Read(CredentialStore.OpenRouterKey);
        if (key is null) { KeyStatus.Text = "Вставьте ключ"; return; }
        CheckKeyButton.IsEnabled = false;
        KeyStatus.Text = "Проверяю ключ…";
        try
        {
            using var http = TranslationHttp.Create(App.Settings.TranslationProxy);
            var info = await new OpenRouterClient(http, () => key, () => App.Settings.OpenRouterApi).CheckKeyAsync(key, CancellationToken.None);
            KeyStatus.Text = info is null ? "Ключ не подходит — проверьте его на openrouter.ai/keys" : "✓ Ключ работает";
        }
        catch (Exception error) when (error is HttpRequestException or TranslationException or TaskCanceledException)
        {
            KeyStatus.Text = $"Нет связи с OpenRouter ({error.Message}). Если он открывается только через VPN — укажите прокси ниже.";
        }
        finally
        {
            CheckKeyButton.IsEnabled = true;
        }
    }

    private void SaveTranslation()
    {
        var s = App.Settings;
        s.Translation = ProviderChoice.SelectedIndex == 1 ? TranslationProvider.Ollama : TranslationProvider.OpenRouter;
        s.TranslationProxy = ProxyBox.Text.Trim();
        s.OllamaUrl = OllamaUrlBox.Text.Trim().Length > 0 ? OllamaUrlBox.Text.Trim() : AppSettings.DefaultOllamaUrl;
        s.OllamaModel = OllamaModelBox.Text.Trim();
        var key = KeyBox.Password.Trim();
        if (key.Length > 0)
        {
            CredentialStore.Write(CredentialStore.OpenRouterKey, key);
            KeyBox.Password = "";
        }
        App.SaveSettings();
    }
}
