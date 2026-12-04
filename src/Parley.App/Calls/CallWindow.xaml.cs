using System.Globalization;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Parley.App.Pages;
using Parley.App.Subtitles;
using Parley.Core;
using Parley.Translate;

namespace Parley.App.Calls;

/// Окно звонка: «Выжимка» (делается по кнопке и сохраняется со звонком) и «Расшифровка».
public sealed partial class CallWindow : Window
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private readonly Guid _id;
    private CancellationTokenSource? _summary;

    public CallWindow(Guid id)
    {
        _id = id;
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "parley.ico"));
        SystemBackdrop = MicaController.IsSupported() ? new MicaBackdrop() : new DesktopAcrylicBackdrop();
        Platform.WindowSizing.ResizeLogical(this, 860, 720);
        // Заголовок окна — в тон теме приложения (иначе светлый над тёмным содержимым).
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        Closed += (_, _) => _summary?.Cancel();
        Load();
    }

    private CallRecord? Call => App.Session.Calls.Get(_id);

    private void Load()
    {
        if (Call is not { } call)
        {
            Heading.Text = "Звонок удалён";
            Tabs.Visibility = SummaryPanel.Visibility = TranscriptPanel.Visibility = Visibility.Collapsed;
            return;
        }
        var started = call.Started.ToLocalTime();
        Title = $"Звонок {started.ToString("d MMM yyyy, HH:mm", Ru)}";
        Heading.Text = Title;
        var people = string.Join(", ", new[] { "Вы" }.Concat(call.Participants));
        Meta.Text = $"{(int)Math.Max(1, call.Duration.TotalMinutes)} мин · {people} · реплик: {call.Lines.Count}";
        ShowSummary(call);
        ShowTranscript(call);
    }

    private void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var summary = sender.SelectedItem == SummaryTab;
        SummaryPanel.Visibility = summary ? Visibility.Visible : Visibility.Collapsed;
        TranscriptPanel.Visibility = summary ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- выжимка ----

    private void ShowSummary(CallRecord call)
    {
        SummaryHost.Children.Clear();
        var has = call.Summary is not null;
        if (has) Render(call.Summary!);
        var s = App.Settings;
        var cloud = s.Translation == TranslationProvider.OpenRouter;
        SummaryHint.Text = has ? "" :
            "Выжимки ещё нет. Модель синхронного перевода прочитает расшифровку и выпишет суть, договорённости, задачи (кто — что — срок) и открытые вопросы — только то, что прозвучало."
            + (cloud ? $" Расшифровка уйдёт в OpenRouter ({s.OpenRouterModel})." : "");
        SummaryHint.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        SummaryMeta.Text = has && call.SummaryDate is { } date
            ? $"Сделано {date.ToLocalTime().ToString("d MMM, HH:mm", Ru)} · {call.SummaryModel}" : "";
        MakeButton.Content = has ? "Пересоздать" : "Сделать выжимку";
        CopySummaryButton.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnMake(object sender, RoutedEventArgs e)
    {
        if (Call is not { } call) return;
        _summary = new CancellationTokenSource();
        SetWorking(true);
        SummaryHint.Visibility = Visibility.Visible;
        SummaryHint.Text = "Модель читает расшифровку…";
        var summarizer = App.Session.CreateSummarizer();
        try
        {
            var token = _summary.Token;
            var text = await Task.Run(() => summarizer.SummarizeAsync(call, partial => DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested) return;
                if (partial.StartsWith("Читаю расшифровку", StringComparison.Ordinal)) { SummaryHint.Text = partial; return; }
                SummaryHint.Visibility = Visibility.Collapsed;
                SummaryHost.Children.Clear();
                Render(partial);
            }), token), token);
            call.Summary = text;
            call.SummaryDate = DateTimeOffset.Now;
            call.SummaryModel = summarizer.ModelName;
            App.Session.Calls.Save(call);
            ShowSummary(call);
        }
        catch (OperationCanceledException)
        {
            ShowSummary(call);
        }
        catch (Exception error)
        {
            Log.Write($"calls: summary failed {error.GetType().Name}: {error.Message}");
            ShowSummary(call);
            SummaryHint.Visibility = Visibility.Visible;
            SummaryHint.Text = $"Выжимка не получилась: {(error is TranslationException ? error.Message : "ошибка модели")}";
        }
        finally
        {
            SetWorking(false);
        }
    }

    private void OnStopSummary(object sender, RoutedEventArgs e) => _summary?.Cancel();

    private void SetWorking(bool working)
    {
        Working.IsActive = working;
        MakeButton.IsEnabled = !working;
        StopButton.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCopySummary(object sender, RoutedEventArgs e)
    {
        if (Call?.Summary is { } summary) Clipboard.Copy(summary);
    }

    /// Markdown выжимки: «## Заголовок», «- пункт», **жирный** — остальное абзацами.
    private void Render(string markdown)
    {
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            if (line.StartsWith('#'))
            {
                block.Text = line.TrimStart('#', ' ');
                block.FontWeight = FontWeights.SemiBold;
                block.FontSize = 15;
                block.Margin = new Thickness(0, 8, 0, 0);
            }
            else if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
            {
                block.Margin = new Thickness(14, 0, 0, 0);
                block.Inlines.Add(new Run { Text = "•  " });
                AddInline(block, line.TrimStart()[2..]);
            }
            else
            {
                AddInline(block, line);
            }
            SummaryHost.Children.Add(block);
        }
    }

    private static void AddInline(TextBlock block, string text)
    {
        var parts = text.Split("**");
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            var run = new Run { Text = parts[i] };
            if (i % 2 == 1) block.Inlines.Add(new Bold { Inlines = { run } }); else block.Inlines.Add(run);
        }
    }

    // ---- расшифровка ----

    private void ShowTranscript(CallRecord call)
    {
        TranscriptHost.Children.Clear();
        foreach (var line in call.Lines)
        {
            var who = line.Mine ? 0 : line.Speaker ?? -1;
            var head = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
            head.Inlines.Add(new Run
            {
                Text = call.SpeakerName(line),
                Foreground = who >= 0 ? new SolidColorBrush(Darken(SpeakerColors.Of(who))) : (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            });
            head.Inlines.Add(new Run { Text = $"  {line.Time.ToLocalTime():HH:mm:ss}", Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"], FontWeight = FontWeights.Normal });
            var panel = new StackPanel { Spacing = 1 };
            panel.Children.Add(head);
            panel.Children.Add(new TextBlock { Text = line.Original, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
            if (line.Translation is { } translation)
                panel.Children.Add(new TextBlock
                {
                    Text = translation,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                });
            TranscriptHost.Children.Add(panel);
        }
    }

    /// Цвета подписей из окна субтитров рассчитаны на тёмный фон — в светлом окне чуть темнее.
    private static Windows.UI.Color Darken(Windows.UI.Color c) =>
        Application.Current.RequestedTheme == ApplicationTheme.Light
            ? Windows.UI.Color.FromArgb(255, (byte)(c.R * 0.6), (byte)(c.G * 0.6), (byte)(c.B * 0.6))
            : c;

    private void OnCopyTranscript(object sender, RoutedEventArgs e)
    {
        if (Call is { } call) Clipboard.Copy(call.Transcript(withTranslation: true));
    }
}
