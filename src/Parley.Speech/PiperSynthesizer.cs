using Parley.Core;
using SherpaOnnx;

namespace Parley.Speech;

/// Озвучка перевода — голос Piper (VITS) через sherpa-onnx, на процессоре. Одна фраза за раз.
public sealed class PiperSynthesizer : ISynthesizer, IDisposable
{
    private readonly OfflineTts _tts;
    private readonly Lock _gate = new();

    public string VoiceId { get; }
    public int SampleRate => _tts.SampleRate;

    public PiperSynthesizer(string voiceDir, string voiceId)
    {
        VoiceId = voiceId;
        var config = new OfflineTtsConfig();
        config.Model.Vits.Model = Directory.GetFiles(voiceDir, "*.onnx").First();
        config.Model.Vits.Tokens = Path.Combine(voiceDir, "tokens.txt");
        config.Model.Vits.DataDir = Path.Combine(voiceDir, "espeak-ng-data");
        config.Model.NumThreads = 2;
        config.Model.Provider = "cpu";
        config.MaxNumSentences = 1;
        _tts = new OfflineTts(config);
        Log.Write($"tts: {voiceId} loaded, {_tts.SampleRate} Hz");
    }

    public Task<float[]> SpeakAsync(string text, string voice, CancellationToken cancel) =>
        Task.Run(() =>
        {
            lock (_gate)
            {
                cancel.ThrowIfCancellationRequested();
                var audio = _tts.Generate(text, 1.0f, 0);
                return audio.Samples;
            }
        }, cancel);

    public void Dispose() => _tts.Dispose();
}
