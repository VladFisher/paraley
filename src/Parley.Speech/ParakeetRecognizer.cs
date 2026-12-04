using Parley.Core;
using SherpaOnnx;

namespace Parley.Speech;

/// Parakeet TDT 0.6b v3 int8 через sherpa-onnx, только CPU. Замеры этапа 0: фраза 5 с — 0,29 с на 4 потоках.
/// Одна фраза за раз: распознаватель не рассчитан на параллельные вызовы.
public sealed class ParakeetRecognizer : IRecognizer, IDisposable
{
    private readonly OfflineRecognizer _recognizer;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ParakeetRecognizer(string modelDir)
    {
        var config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = SpeechFormat.SampleRate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = Path.Combine(modelDir, "encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = Path.Combine(modelDir, "decoder.int8.onnx");
        config.ModelConfig.Transducer.Joiner = Path.Combine(modelDir, "joiner.int8.onnx");
        config.ModelConfig.Tokens = Path.Combine(modelDir, "tokens.txt");
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.NumThreads = Threads;
        config.ModelConfig.Provider = "cpu";
        config.DecodingMethod = "greedy_search";
        _recognizer = new OfflineRecognizer(config);
        Log.Write($"asr: parakeet loaded, threads {Threads}");
    }

    /// 4 потока — лучший результат этапа 0; на слабых процессорах — половина ядер.
    public static int Threads => Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    public async Task<string> RecognizeAsync(ReadOnlyMemory<float> samples, CancellationToken cancel)
    {
        await _gate.WaitAsync(cancel);
        try
        {
            return await Task.Run(() =>
            {
                using var stream = _recognizer.CreateStream();
                stream.AcceptWaveform(SpeechFormat.SampleRate, samples.ToArray());
                _recognizer.Decode(stream);
                return stream.Result.Text.Trim();
            }, cancel);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _recognizer.Dispose();
        _gate.Dispose();
    }
}
