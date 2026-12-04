using Parley.Core;
using SherpaOnnx;

namespace Parley.Speech;

/// «Мой голос»: Pocket TTS (Kyutai, CC-BY-4.0) через sherpa-onnx повторяет голос по образцу.
/// Только английский. Замер на ПК: фраза 3–5 с синтезируется за 1–1,7 с; с образцом ~11 с голос заметно ближе, чем с 4 с.
public sealed class CloneSynthesizer : ISynthesizer, IDisposable
{
    public const string ModelName = "sherpa-onnx-pocket-tts-int8-2026-01-26";

    private readonly OfflineTts _tts;
    private readonly float[] _reference;
    private readonly string _referenceText;
    private readonly Lock _gate = new();

    public int SampleRate => _tts.SampleRate;

    public CloneSynthesizer(string modelDir, float[] reference16k, string referenceText)
    {
        var config = new OfflineTtsConfig();
        config.Model.NumThreads = 4;
        config.Model.Provider = "cpu";
        config.Model.Pocket.LmFlow = Path.Combine(modelDir, "lm_flow.int8.onnx");
        config.Model.Pocket.LmMain = Path.Combine(modelDir, "lm_main.int8.onnx");
        config.Model.Pocket.Encoder = Path.Combine(modelDir, "encoder.onnx");
        config.Model.Pocket.Decoder = Path.Combine(modelDir, "decoder.int8.onnx");
        config.Model.Pocket.TextConditioner = Path.Combine(modelDir, "text_conditioner.onnx");
        config.Model.Pocket.VocabJson = Path.Combine(modelDir, "vocab.json");
        config.Model.Pocket.TokenScoresJson = Path.Combine(modelDir, "token_scores.json");
        config.Model.Pocket.VoiceEmbeddingCacheCapacity = 4; // отпечаток образца не пересчитывать на каждой фразе
        _tts = new OfflineTts(config);
        _reference = reference16k;
        _referenceText = referenceText;
        Log.Write($"tts: my voice loaded, {_tts.SampleRate} Hz");
    }

    public Task<float[]> SpeakAsync(string text, string voice, CancellationToken cancel) =>
        Task.Run(() =>
        {
            lock (_gate)
            {
                cancel.ThrowIfCancellationRequested();
                var generation = new OfflineTtsGenerationConfig
                {
                    ReferenceAudio = _reference,
                    ReferenceSampleRate = SpeechFormat.SampleRate,
                    ReferenceText = _referenceText,
                    Speed = 1.0f,
                };
                return _tts.GenerateWithConfig(text, generation, null!).Samples;
            }
        }, cancel);

    public void Dispose() => _tts.Dispose();
}
