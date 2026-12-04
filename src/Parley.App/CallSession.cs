using System.Threading.Channels;
using Microsoft.UI.Dispatching;
using Parley.App.Platform;
using Parley.App.Subtitles;
using Parley.Audio;
using Parley.Core;
using Parley.Speech;
using Parley.Translate;

namespace Parley.App;

/// Синхронный перевод: звук системы → фразы по паузам → Parakeet + отпечаток голоса → перевод → окно субтитров.
/// Фразы распознаются по очереди (порядок строк сохраняется), переводы идут параллельно и дописываются в свою строку.
/// Голос узнаётся, пока Parakeet распознаёт речь.
public sealed class CallSession
{
    private readonly DispatcherQueue _ui;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Prompts _prompts;
    private CallTranslator? _translator;
    private ParakeetRecognizer? _recognizer;
    private SpeakerEmbedder? _embedder;
    private readonly SpeakerTracker _speakers = new();
    private readonly Lock _speakersGate = new();
    /// Какой запомненный голос — какой собеседник этого звонка (только поток интерфейса).
    private readonly Dictionary<int, Guid> _bookIds = [];
    private SubtitlesWindow? _window;
    private CancellationTokenSource? _run;
    private int _nextLine;

    public SubtitlesModel Model { get; } = new();
    public VoiceBook Voices { get; } = new(AppPaths.Voices);
    public VoiceOut Voice { get; }
    public CallStore Calls { get; } = new(AppPaths.Calls);
    private DateTimeOffset _started;
    public bool IsRunning { get; private set; }
    public event Action<bool>? StateChanged;

    public CallSession(DispatcherQueue ui)
    {
        _ui = ui;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Parley/0.1");
        _prompts = Prompts.LoadDefault();
        Model.Renamed += OnRenamed;
        Voice = new VoiceOut(Ui, Model, () => _translator, () => _recognizer, _http);
    }

    /// Клавиша «говорю» работает, пока идёт перевод и включена озвучка вашей речи.
    public bool TalkEnabled => IsRunning && App.Settings.VoiceEnabled;

    /// Поменяли язык, голос, микрофон или «микрофон в кабель» — применить к идущему звонку.
    public void VoiceSettingsChanged()
    {
        _window?.UpdateVoiceVisibility();
        var needed = (IsRunning && (App.Settings.VoiceEnabled || App.Settings.MicPassthrough != MicPassthrough.Off))
                     || App.Settings.MicPassthrough == MicPassthrough.Always;
        if (!needed) { Voice.Close(); return; }
        Voice.Close();
        Voice.Open();
        Voice.ApplyPassthrough(IsRunning);
        if (IsRunning && App.Settings.VoiceEnabled) Voice.Prepare();
        if (IsRunning) Model.Status = ListeningStatus();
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
        _started = DateTimeOffset.Now;
        _bookIds.Clear();
        var dim = _embedder?.Dim ?? 0;
        lock (_speakersGate) _speakers.Reset(App.Settings.RememberVoices ? Voices.Voices.Where(v => v.Embedding.Length == dim) : []);
        Model.Status = "Включаю…";
        _window ??= new SubtitlesWindow(Model, Stop);
        _window.ShowQuietly();
        if (App.Settings.VoiceEnabled || App.Settings.MicPassthrough != MicPassthrough.Off)
        {
            Voice.Open();
            Voice.ApplyPassthrough(callActive: true);
        }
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
        RefreshRememberedVoices();
        SaveCall();
        if (App.Settings.MicPassthrough == MicPassthrough.Always) { Voice.Interrupt(); Voice.ApplyPassthrough(callActive: false); }
        else Voice.Close();
        _window?.Hide();
        StateChanged?.Invoke(false);
    }

    public void Shutdown()
    {
        Stop();
        _window?.CloseForExit();
        Voice.Dispose();
        _recognizer?.Dispose();
        _embedder?.Dispose();
    }

    private readonly SemaphoreSlim _recognizerGate = new(1, 1);

    /// Распознавание вне звонка (образец «Моего голоса»): скачать модели и загрузить Parakeet, если ещё нет.
    public async Task<ParakeetRecognizer> RecognizerAsync()
    {
        await _recognizerGate.WaitAsync();
        try
        {
            if (_recognizer is not null) return _recognizer;
            await ModelStore.EnsureAsync(AppPaths.Models, _http, _ => { }, CancellationToken.None);
            _recognizer ??= await Task.Run(() => new ParakeetRecognizer(ModelStore.ParakeetDir(AppPaths.Models)));
            return _recognizer;
        }
        finally
        {
            _recognizerGate.Release();
        }
    }

    /// Звонок закончился: расшифровка — во вкладку «Звонки» (если сохранение не выключено).
    private void SaveCall()
    {
        if (!App.Settings.SaveCalls || Model.History.Count == 0) return;
        var call = new CallRecord
        {
            Started = _started,
            Duration = DateTimeOffset.Now - _started,
            Lines = Model.History.Select(l => new CallLine(
                new DateTimeOffset(l.Time), l.Speaker is > 0 ? l.Speaker : null, l.Speaker == 0, l.Original,
                l.SameLanguage ? null : l.Translation)).ToList(),
            Names = Model.Names.ToDictionary(),
        };
        try
        {
            Calls.Save(call);
            Log.Write($"calls: saved, {call.Lines.Count} lines");
        }
        catch (IOException error)
        {
            Log.Write($"calls: save failed {error.Message}");
        }
    }

    /// Выжимка — моделью перевода, через тот же прокси.
    public CallSummarizer CreateSummarizer()
    {
        var http = TranslationHttp.Create(App.Settings.TranslationProxy);
        return new CallSummarizer(_prompts, () => App.Settings,
            new OpenRouterClient(http, () => CredentialStore.Read(CredentialStore.OpenRouterKey), () => App.Settings.OpenRouterApi),
            new OllamaClient(_http, () => App.Settings.OllamaUrl));
    }

    /// Вы назвали собеседника — запоминаем его голос (если это разрешено в настройках).
    private void OnRenamed(int speaker, string name)
    {
        if (!App.Settings.RememberVoices || name.Length == 0) return;
        float[]? embedding;
        lock (_speakersGate) embedding = _speakers.EmbeddingOf(speaker);
        if (embedding is null) return;
        _bookIds[speaker] = Voices.Upsert(_bookIds.TryGetValue(speaker, out var id) ? id : null, name, embedding);
    }

    /// Конец звонка: отпечатки названных собеседников уточнены фразами звонка — сохраняем свежие.
    private void RefreshRememberedVoices()
    {
        if (!App.Settings.RememberVoices) return;
        foreach (var (speaker, id) in _bookIds)
        {
            if (Model.CustomName(speaker) is not { } name) continue;
            float[]? embedding;
            lock (_speakersGate) embedding = _speakers.EmbeddingOf(speaker);
            if (embedding is not null) Voices.Upsert(id, name, embedding);
        }
    }

    public void ApplyCaptureExclusion() => _window?.ApplyCaptureExclusion(App.Settings.HideFromScreenCapture);

    public void Ui(Action action) => _ui.TryEnqueue(() => action());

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
            if (_embedder is null)
            {
                _embedder = await Task.Run(() => new SpeakerEmbedder(ModelStore.SpeakerPath(AppPaths.Models)), cancel);
                // Голоса, запомненные моделью другого размера, сравнивать нельзя.
                var dim = _embedder.Dim;
                lock (_speakersGate)
                    _speakers.Reset(App.Settings.RememberVoices ? Voices.Voices.Where(v => v.Embedding.Length == dim) : []);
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
            if (App.Settings.VoiceEnabled) Voice.Prepare();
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

    private string ListeningStatus()
    {
        var s = App.Settings;
        if (s.Translation == TranslationProvider.OpenRouter && CredentialStore.Read(CredentialStore.OpenRouterKey) is null)
            return "Нет ключа OpenRouter — только оригинал";
        if (s.VoiceEnabled && Voice.Problem is { } problem) return problem;
        return "Слушаю звонок…";
    }

    private async Task HandlePhraseAsync(float[] phrase, CancellationToken cancel)
    {
        var started = DateTime.Now;
        var seconds = phrase.Length / 16000.0;
        var voice = Task.Run(() => Identify(phrase, seconds), cancel);
        var text = await _recognizer!.RecognizeAsync(phrase, cancel);
        Log.Write($"call: phrase {seconds:F1} s recognized in {(DateTime.Now - started).TotalMilliseconds:F0} ms, {text.Length} chars");
        var who = await voice;
        if (text.Length == 0) return;
        // Ваша озвучка, вернувшаяся звуком со стороны собеседника, — не его реплика.
        if (Voice.IsEchoOfMine(text))
        {
            Log.Write("call: dropped echo of own voice");
            return;
        }
        var language = App.Settings.SubtitleLanguage;
        var id = _nextLine++;
        var added = new TaskCompletionSource<(SubtitleLine, IReadOnlyList<string>)>();
        Ui(() =>
        {
            // Запомненный голос — сразу с именем.
            if (who is { Known: { } known, Name: { } name })
            {
                Model.SetKnownName(who.Number, name);
                _bookIds.TryAdd(who.Number, known);
            }
            var context = Model.RecentOriginals();
            var line = Model.CreateLine(id, text, who?.Number);
            Model.Add(line);
            if (Model.Status.StartsWith("Не вышло", StringComparison.Ordinal)) Model.Status = ListeningStatus();
            added.SetResult((line, context));
        });
        var (line, context) = await added.Task;

        if (LanguageGuess.IsIn(language, text))
        {
            Ui(() => line.SameLanguage = true);
            return;
        }
        if (App.Settings.Translation == TranslationProvider.OpenRouter && CredentialStore.Read(CredentialStore.OpenRouterKey) is null) return;
        _ = TranslateAsync(line, language, context, cancel);
    }

    private SpeakerTracker.Identity? Identify(float[] phrase, double seconds)
    {
        try
        {
            var embedding = _embedder!.Embed(phrase);
            lock (_speakersGate) return _speakers.Identify(embedding, seconds, Log.Write);
        }
        catch (Exception error)
        {
            Log.Write($"speakers: embedding failed {error.GetType().Name}: {error.Message}");
            return null;
        }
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
