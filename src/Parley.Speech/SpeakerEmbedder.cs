using SherpaOnnx;

namespace Parley.Speech;

/// Голосовой отпечаток фразы — NeMo TitaNet small (192 числа) через sherpa-onnx.
/// Отпечаток надёжен на фразе от секунды; берём не больше первых 10 с.
public sealed class SpeakerEmbedder : ISpeakerEmbedder, IDisposable
{
    private const int MaxSamples = SpeechFormat.SampleRate * 10;
    private readonly SpeakerEmbeddingExtractor _extractor;
    private readonly Lock _gate = new();

    public SpeakerEmbedder(string modelPath)
    {
        var config = new SpeakerEmbeddingExtractorConfig
        {
            Model = modelPath,
            NumThreads = 1,
            Provider = "cpu",
        };
        _extractor = new SpeakerEmbeddingExtractor(config);
    }

    /// Размер отпечатка: запомненные голоса другой модели с ним не сравниваются.
    public int Dim => _extractor.Dim;

    public float[] Embed(ReadOnlySpan<float> samples)
    {
        var clip = samples.Length > MaxSamples ? samples[..MaxSamples].ToArray() : samples.ToArray();
        lock (_gate)
        {
            using var stream = _extractor.CreateStream();
            stream.AcceptWaveform(SpeechFormat.SampleRate, clip);
            stream.InputFinished();
            return _extractor.Compute(stream);
        }
    }

    public void Dispose() => _extractor.Dispose();
}
