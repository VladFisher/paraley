using System.Threading.Channels;
using Microsoft.UI.Dispatching;
using Parley.App.Platform;
using Parley.App.Subtitles;
using Parley.Audio;
using Parley.Core;
using Parley.Speech;
using Parley.Translate;

namespace Parley.App;

/// Синхронный перевод: звук системы → фразы по паузам → Parakeet → перевод → окно субтитров.
/// Фразы распознаются по очереди (порядок строк сохраняется), переводы идут параллельно и дописываются в свою строку.
public sealed class CallSession
{
    private readonly DispatcherQueue _ui;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Prompts _prompts;
    private CallTranslator? _translator;
    private ParakeetRecognizer? _recognizer;
    private SubtitlesWindow? _window;
    private CancellationTokenSource? _run;
    private int _nextLine;

    public SubtitlesModel Model { get; } = new();
    public bool IsRunning { get; private set; }
    public event Action<bool>? StateChanged;

    public CallSession(DispatcherQueue ui)
    {
        _ui = ui;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Parley/0.1");
        _prompts = Prompts.LoadDefault();
    }

    public void Toggle()
    {
        if (IsRunning) Stop(); else Start();
    }

    public void Start()
    {
        if (IsRunning) return;
        IsRunning = true;
        Log.Write("call: start");
        Model.Clear();
        Model.Status = "Включаю…";
        _window ??= new SubtitlesWindow(Model, Stop);
        _window.ShowQuietly();
        _run = new CancellationTokenSource();
        // Весь конвейер — в пуле потоков (MTA): звуковые COM-объекты Windows не работают из потока интерфейса (STA).
        var token = _run.Token;
        _ = Task.Run(() => RunAsync(token));
        StateChanged?.Invoke(true);
    }

    public void Stop()
    {
        if (!IsRunning) return;
        IsRunning = false;
        Log.Write("call: stop");
        _run?.Cancel();
        _run = null;
        _window?.Hide();
        StateChanged?.Invoke(false);
    }

    public void Shutdown()
    {
        Stop();
        _window?.CloseForExit();
        _recognizer?.Dispose();
    }

    public void ApplyCaptureExclusion() => _window?.ApplyCaptureExclusion(App.Settings.HideFromScreenCapture);

    private void Ui(Action action) => _ui.TryEnqueue(() => action());

    private async Task RunAsync(CancellationToken cancel)
    {
        SystemAudioCapture? capture = null;
        SileroPhraseSplitter? splitter = null;
        try
        {
            await ModelStore.EnsureAsync(AppPaths.Models, _http, status => Ui(() => Model.Status = status), cancel);
            if (_recognizer is null)
            {
                Ui(() => Model.Status = "Загружаю модель распознавания…");
                _recognizer = await Task.Run(() => new ParakeetRecognizer(ModelStore.ParakeetDir(AppPaths.Models)), cancel);
            }
            // Прокси и адрес API берутся на момент включения: поменяли в настройках — перевключите перевод.
            var translationHttp = TranslationHttp.Create(App.Settings.TranslationProxy);
            _translator = new CallTranslator(_prompts, () => App.Settings,
                new OpenRouterClient(translationHttp, () => CredentialStore.Read(CredentialStore.OpenRouterKey), () => App.Settings.OpenRouterApi),
                new OllamaClient(_http, () => App.Settings.OllamaUrl));
            splitter = new SileroPhraseSplitter(ModelStore.VadPath(AppPaths.Models));
            capture = await SystemAudioCapture.CreateAsync();
            Log.Write($"call: capture {capture.Format}");

            var audio = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true });
            capture.Chunk += chunk => audio.Writer.TryWrite(chunk);
            capture.Start();
            Ui(() => Model.Status = ListeningStatus());

            await foreach (var chunk in audio.Reader.ReadAllAsync(cancel))
                foreach (var phrase in splitter.Push(chunk))
                    await HandlePhraseAsync(phrase, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error)
        {
            Log.Write($"call: failed {error.GetType().Name}: {error.Message}");
            Ui(() => Model.Status = $"Не вышло: {error.Message}");
        }
        finally
        {
            capture?.Dispose();
            splitter?.Dispose();
        }
    }

    private static string ListeningStatus()
    {
        var s = App.Settings;
        if (s.Translation == TranslationProvider.OpenRouter && CredentialStore.Read(CredentialStore.OpenRouterKey) is null)
            return "Нет ключа OpenRouter — только оригинал";
        return "Слушаю звонок…";
    }

    private async Task HandlePhraseAsync(float[] phrase, CancellationToken cancel)
    {
        var started = DateTime.Now;
        var text = await _recognizer!.RecognizeAsync(phrase, cancel);
        Log.Write($"call: phrase {phrase.Length / 16000.0:F1} s recognized in {(DateTime.Now - started).TotalMilliseconds:F0} ms, {text.Length} chars");
        if (text.Length == 0) return;
        var language = App.Settings.SubtitleLanguage;
        var line = new SubtitleLine(_nextLine++, text, DateTime.Now);
        var added = new TaskCompletionSource<IReadOnlyList<string>>();
        Ui(() =>
        {
            var context = Model.RecentOriginals();
            Model.Add(line);
            if (Model.Status.StartsWith("Не вышло", StringComparison.Ordinal)) Model.Status = ListeningStatus();
            added.SetResult(context);
        });
        var context = await added.Task;

        if (LanguageGuess.IsIn(language, text))
        {
            Ui(() => line.SameLanguage = true);
            return;
        }
        if (ListeningStatus() != "Слушаю звонок…") return;
        _ = TranslateAsync(line, language, context, cancel);
    }

    private async Task TranslateAsync(SubtitleLine line, TranslationLanguage language, IReadOnlyList<string> context, CancellationToken cancel)
    {
        try
        {
            var started = DateTime.Now;
            var translation = await _translator!.TranslateIncomingAsync(line.Original, language, context, cancel);
            Log.Write($"call: line {line.Id} translated in {(DateTime.Now - started).TotalMilliseconds:F0} ms");
            Ui(() => line.Translation = translation);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error)
        {
            Log.Write($"call: translation failed {error.GetType().Name}: {error.Message}");
            var message = error is TranslationException ? error.Message : "перевод не удался";
            Ui(() => { line.Failed = true; Model.Status = $"Не вышло: {message}"; });
        }
    }
}
