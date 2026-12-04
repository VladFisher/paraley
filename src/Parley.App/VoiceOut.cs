using Parley.App.Platform;
using Parley.App.Subtitles;
using Parley.Audio;
using Parley.Core;
using Parley.Speech;
using Parley.Translate;

namespace Parley.App;

/// Озвучка вашей речи: удерживаете клавишу и говорите → Parakeet → перевод потоком → голос Piper
/// по предложениям → «CABLE Input». Реплики идут очередью: следующая звучит после предыдущей.
/// Короткое нажатие клавиши или «Стоп» прерывает озвучку. Микрофон в кабель без клавиши — по настройке.
public sealed class VoiceOut : IDisposable
{
    private const int PreRollSamples = 16000 * 3 / 10; // 0,3 с до нажатия — чтобы не терять начало слова
    private const int MinimumSamples = 16000 * 4 / 10;

    private readonly Action<Action> _ui;
    private readonly SubtitlesModel _model;
    private readonly Func<CallTranslator?> _translator;
    private readonly Func<ParakeetRecognizer?> _recognizer;
    private readonly HttpClient _http;

    private MicrophoneCapture? _mic;
    private CableOutput? _cable;
    private ISynthesizer? _voice;
    private string? _voiceKey;
    private readonly SemaphoreSlim _voiceGate = new(1, 1);

    private readonly Lock _recordGate = new();
    private readonly Queue<float> _preRoll = new();
    private List<float>? _recording;

    private Task _queue = Task.CompletedTask;
    private CancellationTokenSource _generation = new();
    private int _busy;

    /// Ваши переводы за последние 30 с — чтобы отбросить их эхо со стороны собеседника.
    private readonly List<(DateTime Time, string Text)> _recent = [];

    public bool HasCable => _cable?.HasCable ?? false;
    public string? MicrophoneName => _mic?.Name;

    public VoiceOut(Action<Action> ui, SubtitlesModel model, Func<CallTranslator?> translator,
        Func<ParakeetRecognizer?> recognizer, HttpClient http)
    {
        _ui = ui;
        _model = model;
        _translator = translator;
        _recognizer = recognizer;
        _http = http;
    }

    /// Микрофон и кабель: открыты, пока идёт перевод (или всегда — для «микрофон в кабель: всегда»).
    public void Open()
    {
        if (_cable is not null) return;
        try
        {
            _cable = new CableOutput();
            using var device = AudioDevices.PickMicrophone(App.Settings.MicrophoneId);
            if (device is null)
            {
                Log.Write("voice: no microphone");
            }
            else
            {
                _mic = new MicrophoneCapture(device);
                _mic.Chunk += OnMic16k;
                _mic.Raw += raw => _cable?.FeedMicrophone(raw, _mic!.DeviceRate);
                _mic.Start();
                Log.Write($"voice: microphone {_mic.Name}, {_mic.DeviceRate} Hz");
            }
            ApplyPassthrough(callActive: true);
        }
        catch (Exception error)
        {
            Log.Write($"voice: open failed {error.GetType().Name}: {error.Message}");
            Close();
        }
    }

    public void Close()
    {
        Interrupt();
        _mic?.Dispose();
        _mic = null;
        _cable?.Dispose();
        _cable = null;
    }

    public void ApplyPassthrough(bool callActive)
    {
        if (_cable is null) return;
        _cable.MicPassthrough = App.Settings.MicPassthrough switch
        {
            MicPassthrough.Always => true,
            MicPassthrough.DuringTranslation => callActive,
            _ => false,
        };
    }

    /// Озвучивать ли сейчас: что звучит и есть ли чем.
    public string? Problem
    {
        get
        {
            var s = App.Settings;
            if (VoiceCatalog.Pick(s.VoiceLanguage, s.VoiceGender) is null)
                return $"{s.VoiceLanguage.Title()} язык голосом пока не озвучить — выберите другой язык озвучки";
            if (_mic is null) return "Нет микрофона — озвучка вашей речи не работает";
            if (!HasCable) return "Нет VB-CABLE: перевод вашей речи звучит в динамиках, собеседник его не услышит";
            if (s.MyVoice && MyVoiceSample.Load() is null) return "Образец вашего голоса не записан — звучит обычный голос";
            if (s.MyVoice && s.VoiceLanguage != TranslationLanguage.English)
                return $"Ваш голос говорит только по-английски — для языка «{s.VoiceLanguage.Title()}» звучит обычный голос";
            return null;
        }
    }

    // ---- клавиша ----

    public void BeginRecording()
    {
        if (_mic is null) return;
        lock (_recordGate) _recording = [.. _preRoll];
        if (_cable is not null) _cable.Recording = true;
        _ui(() => _model.Recording = true);
    }

    public void CancelRecording()
    {
        lock (_recordGate) _recording = null;
        if (_cable is not null) _cable.Recording = false;
        _ui(() => _model.Recording = false);
    }

    public void EndRecording(double heldMs)
    {
        float[]? samples;
        lock (_recordGate)
        {
            samples = _recording?.ToArray();
            _recording = null;
        }
        if (_cable is not null) _cable.Recording = false;
        _ui(() => _model.Recording = false);
        if (heldMs < Platform.TalkKeyHook.ShortTapMs)
        {
            Interrupt(); // короткое нажатие — «стоп»
            return;
        }
        if (samples is null || samples.Length < MinimumSamples) return;
        var generation = _generation.Token;
        var previous = _queue;
        Interlocked.Increment(ref _busy);
        _ui(() => _model.Speaking = true);
        _queue = Task.Run(async () =>
        {
            try { await SpeakAsync(samples, previous, generation); }
            catch (OperationCanceledException) { }
            catch (Exception error) { Log.Write($"voice: failed {error.GetType().Name}: {error.Message}"); }
            finally
            {
                if (Interlocked.Decrement(ref _busy) == 0) _ui(() => _model.Speaking = false);
            }
        });
    }

    /// Прервать озвучку: очередь реплик и то, что звучит.
    public void Interrupt()
    {
        _generation.Cancel();
        _generation = new CancellationTokenSource();
        _cable?.StopSpeech();
        _ui(() => _model.Speaking = false);
    }

    private void OnMic16k(float[] samples)
    {
        lock (_recordGate)
        {
            if (_recording is not null)
            {
                _recording.AddRange(samples);
                return;
            }
            foreach (var s in samples) _preRoll.Enqueue(s);
            while (_preRoll.Count > PreRollSamples) _preRoll.Dequeue();
        }
    }

    public bool IsEchoOfMine(string heard)
    {
        lock (_recent)
        {
            _recent.RemoveAll(r => DateTime.Now - r.Time > TimeSpan.FromSeconds(30));
            return EchoFilter.IsEcho(heard, _recent.Select(r => r.Text));
        }
    }

    // ---- реплика ----

    private async Task SpeakAsync(float[] samples, Task previous, CancellationToken cancel)
    {
        var started = DateTime.Now;
        var recognizer = _recognizer() ?? throw new InvalidOperationException("распознавание ещё не готово");
        var text = await recognizer.RecognizeAsync(samples, cancel);
        Log.Write($"voice: {samples.Length / 16000.0:F1} s recognized in {(DateTime.Now - started).TotalMilliseconds:F0} ms, {text.Length} chars");
        if (text.Length == 0) return;

        var language = App.Settings.VoiceLanguage;
        var added = new TaskCompletionSource<(SubtitleLine, IReadOnlyList<string>)>();
        _ui(() =>
        {
            var context = _model.RecentOriginals(4);
            var line = _model.CreateLine(-1, text, 0);
            _model.Add(line);
            added.SetResult((line, context));
        });
        var (line, context) = await added.Task;

        var translator = _translator();
        if (VoiceCatalog.Pick(language, App.Settings.VoiceGender) is null || translator is null || _cable is null) return;

        // Голос готовится, пока модель переводит.
        var voiceReady = EnsureVoiceAsync(language, App.Settings.VoiceGender, cancel);

        // Куски перевода озвучиваются по мере готовности; прошлая реплика договаривается первой.
        var chunks = System.Threading.Channels.Channel.CreateUnbounded<string>();
        var speaking = Task.Run(async () =>
        {
            await previous;
            var voice = await voiceReady;
            var first = true;
            await foreach (var chunk in chunks.Reader.ReadAllAsync(cancel))
            {
                var audio = await voice.SpeakAsync(chunk, "", cancel);
                cancel.ThrowIfCancellationRequested();
                var done = new TaskCompletionSource();
                _cable.Play(audio, voice.SampleRate, null, () => done.TrySetResult());
                if (first)
                {
                    first = false;
                    Log.Write($"voice: first audio {(DateTime.Now - started).TotalSeconds:F2} s after key up");
                }
                // Следующий кусок синтезируем, пока звучит этот, — но очередь в микшере не раздуваем.
                await Task.WhenAny(done.Task, Task.Delay(200, cancel));
            }
        }, cancel);

        var sent = 0;
        string translation;
        try
        {
            translation = await translator.TranslateOutgoingAsync(text, language, context, partial =>
            {
                _ui(() => line.Translation = partial);
                foreach (var chunk in SpokenChunks.Take(partial, ref sent)) chunks.Writer.TryWrite(chunk);
            }, cancel);
            _ui(() => line.Translation = translation);
            var tail = translation.Length > sent ? translation[sent..].Trim() : "";
            if (tail.Length > 0) chunks.Writer.TryWrite(tail);
            lock (_recent) _recent.Add((DateTime.Now, translation));
        }
        catch (TranslationException error)
        {
            _ui(() => { line.Failed = true; _model.Status = $"Не вышло: {error.Message}"; });
        }
        finally
        {
            chunks.Writer.TryComplete();
        }
        await speaking;
    }

    /// Голос озвучки: «Мой голос» (по-английски, если есть образец) или голос Piper нужного пола для языка.
    private async Task<ISynthesizer> EnsureVoiceAsync(TranslationLanguage language, VoiceGender gender, CancellationToken cancel)
    {
        await _voiceGate.WaitAsync(cancel);
        try
        {
            void Status(string status) => _ui(() => _model.Status = status);
            var sample = App.Settings.MyVoice && language == TranslationLanguage.English ? MyVoiceSample.Load() : null;
            if (sample is not null)
            {
                var key = $"my-voice:{sample.Samples.Length}:{sample.Text.GetHashCode()}";
                if (_voiceKey == key && _voice is not null) return _voice;
                await ModelStore.EnsureCloneAsync(AppPaths.Models, _http, Status, cancel);
                var clone = await Task.Run(() => new CloneSynthesizer(ModelStore.CloneDir(AppPaths.Models), sample.Samples, sample.Text), cancel);
                // Первая фраза после загрузки дольше — прогреваем.
                await clone.SpeakAsync("Hello.", "", cancel);
                Replace(clone, key);
                return clone;
            }
            var model = VoiceCatalog.Pick(language, gender) ?? throw new InvalidOperationException("Этот язык голосом пока не озвучить");
            if (_voiceKey == model.Id && _voice is not null) return _voice;
            await ModelStore.EnsureVoiceAsync(AppPaths.Models, model.Id, _http, Status, cancel);
            var piper = await Task.Run(() => new PiperSynthesizer(ModelStore.VoiceDir(AppPaths.Models, model.Id), model.Id), cancel);
            Replace(piper, model.Id);
            return piper;
        }
        finally
        {
            _voiceGate.Release();
        }
    }

    private void Replace(ISynthesizer voice, string key)
    {
        (_voice as IDisposable)?.Dispose();
        _voice = voice;
        _voiceKey = key;
        _ui(() =>
        {
            if (_model.Status.StartsWith("Скачиваю", StringComparison.Ordinal) || _model.Status.StartsWith("Распаковываю", StringComparison.Ordinal))
                _model.Status = "Слушаю звонок…";
        });
    }

    /// Образец перезаписали или удалили — голос пересоздать при следующей реплике.
    public void ForgetVoice()
    {
        _voiceKey = null;
        Prepare();
    }

    /// Заранее подготовить голос — первая реплика не ждёт загрузки.
    public void Prepare()
    {
        if (VoiceCatalog.Pick(App.Settings.VoiceLanguage, App.Settings.VoiceGender) is not null)
            _ = Task.Run(async () =>
            {
                try { await EnsureVoiceAsync(App.Settings.VoiceLanguage, App.Settings.VoiceGender, CancellationToken.None); }
                catch (Exception error) { Log.Write($"voice: prepare failed {error.GetType().Name}: {error.Message}"); }
            });
    }

    /// «Прослушать» в настройках: короткая фраза в динамики (не в кабель).
    public async Task PreviewAsync(TranslationLanguage language, VoiceGender gender)
    {
        var voice = await EnsureVoiceAsync(language, gender, CancellationToken.None);
        var sample = language switch
        {
            TranslationLanguage.Russian => "Привет! Так будет звучать перевод вашей речи.",
            TranslationLanguage.Ukrainian => "Привіт! Так звучатиме переклад вашого мовлення.",
            TranslationLanguage.German => "Hallo! So klingt die Übersetzung Ihrer Rede.",
            TranslationLanguage.French => "Bonjour ! Voici comment sonnera la traduction de votre voix.",
            TranslationLanguage.Spanish => "¡Hola! Así sonará la traducción de tu voz.",
            TranslationLanguage.Italian => "Ciao! Ecco come suonerà la traduzione della tua voce.",
            TranslationLanguage.Chinese => "你好！这就是你的翻译听起来的样子。",
            _ => "Hi! This is how the translation of your speech will sound.",
        };
        var audio = await voice.SpeakAsync(sample, "", CancellationToken.None);
        using var player = new NAudio.Wave.WasapiOut();
        var provider = new NAudio.Wave.BufferedWaveProvider(NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(voice.SampleRate, 1))
        {
            BufferLength = audio.Length * 4 + 4096,
        };
        var bytes = new byte[audio.Length * 4];
        Buffer.BlockCopy(audio, 0, bytes, 0, bytes.Length);
        provider.AddSamples(bytes, 0, bytes.Length);
        player.Init(provider);
        player.Play();
        await Task.Delay(TimeSpan.FromSeconds(audio.Length / (double)voice.SampleRate + 0.3));
    }

    public void Dispose()
    {
        Close();
        (_voice as IDisposable)?.Dispose();
    }
}
