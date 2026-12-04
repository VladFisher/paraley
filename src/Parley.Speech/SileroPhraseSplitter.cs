using SherpaOnnx;

namespace Parley.Speech;

/// Фразы по паузам — детектор речи Silero через sherpa-onnx. Параметры как в Parakey:
/// порог 0,6, пауза 0,5 с, фраза не короче 0,5 с; длиннее 15 с sherpa режет сама на месте потише.
public sealed class SileroPhraseSplitter : IPhraseSplitter, IDisposable
{
    private const int Window = 512;
    private const int MinimumSamples = SpeechFormat.SampleRate / 2;

    private readonly VoiceActivityDetector _vad;
    private readonly float[] _window = new float[Window];
    private int _filled;

    public SileroPhraseSplitter(string modelPath)
    {
        var config = new VadModelConfig();
        config.SileroVad.Model = modelPath;
        config.SileroVad.Threshold = 0.6f;
        config.SileroVad.MinSilenceDuration = 0.5f;
        config.SileroVad.MinSpeechDuration = 0.25f;
        config.SileroVad.MaxSpeechDuration = 15f;
        config.SileroVad.WindowSize = Window;
        config.SampleRate = SpeechFormat.SampleRate;
        config.NumThreads = 1;
        config.Provider = "cpu";
        _vad = new VoiceActivityDetector(config, 60);
    }

    public IReadOnlyList<float[]> Push(ReadOnlySpan<float> samples)
    {
        List<float[]>? phrases = null;
        while (samples.Length > 0)
        {
            var take = Math.Min(Window - _filled, samples.Length);
            samples[..take].CopyTo(_window.AsSpan(_filled));
            _filled += take;
            samples = samples[take..];
            if (_filled < Window) break;
            _filled = 0;
            _vad.AcceptWaveform(_window);
            Drain(ref phrases);
        }
        return phrases ?? (IReadOnlyList<float[]>)[];
    }

    public float[]? Flush()
    {
        _vad.Flush();
        List<float[]>? phrases = null;
        Drain(ref phrases);
        return phrases?.LastOrDefault();
    }

    private void Drain(ref List<float[]>? phrases)
    {
        while (!_vad.IsEmpty())
        {
            var segment = _vad.Front();
            var samples = segment.Samples;
            _vad.Pop();
            if (samples.Length >= MinimumSamples) (phrases ??= []).Add(samples);
        }
    }

    public void Dispose() => _vad.Dispose();
}
