using Parley.Audio;
using Parley.Core;

namespace Parley.App;

/// Запись образца «Моего голоса»: микрофон → обрезка тишины → Parakeet распознаёт, что сказано → сохранение.
public sealed class MyVoiceRecorder
{
    private MicrophoneCapture? _mic;
    private readonly List<float> _samples = [];
    private readonly Lock _gate = new();
    private DateTime _started;

    public bool IsRecording => _mic is not null;
    public double Seconds => IsRecording ? (DateTime.Now - _started).TotalSeconds : 0;

    public void Start()
    {
        if (_mic is not null) return;
        using var device = AudioDevices.PickMicrophone(App.Settings.MicrophoneId)
            ?? throw new InvalidOperationException("Микрофон недоступен");
        lock (_gate) _samples.Clear();
        _mic = new MicrophoneCapture(device);
        _mic.Chunk += chunk => { lock (_gate) _samples.AddRange(chunk); };
        _mic.Start();
        _started = DateTime.Now;
        Log.Write("my voice: recording");
    }

    public void Cancel()
    {
        _mic?.Dispose();
        _mic = null;
    }

    /// Закончить запись и сохранить образец. Ошибка — с понятным текстом.
    public async Task<MyVoiceSample> FinishAsync()
    {
        _mic?.Stop();
        await Task.Delay(150);
        _mic?.Dispose();
        _mic = null;
        float[] raw;
        lock (_gate) raw = [.. _samples];

        var trimmed = MyVoiceSample.Trim(raw);
        var seconds = trimmed.Length / 16000.0;
        if (seconds < MyVoiceSample.MinSeconds)
            throw new InvalidOperationException(seconds < 0.5
                ? "Речь не услышана — говорите громче или ближе к микрофону"
                : $"Получилось {seconds:F1} с — прочитайте текст целиком, нужно хотя бы {MyVoiceSample.MinSeconds:F0} секунды");
        if (seconds > MyVoiceSample.MaxSeconds) trimmed = trimmed[..(int)(MyVoiceSample.MaxSeconds * 16000)];

        var recognizer = await App.Session.RecognizerAsync();
        var text = await recognizer.RecognizeAsync(trimmed, CancellationToken.None);
        if (text.Length < 5) throw new InvalidOperationException("Речь не распознана — попробуйте ещё раз");

        var sample = new MyVoiceSample(trimmed, text);
        sample.Save();
        Log.Write($"my voice: sample saved, {seconds:F1} s");
        return sample;
    }
}
