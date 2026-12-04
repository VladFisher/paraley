namespace Parley.Speech;

/// Звук везде — 16 кГц, моно, float от -1 до 1.
public static class SpeechFormat
{
    public const int SampleRate = 16_000;
}

/// Распознавание фразы целиком (Parakeet TDT 0.6b v3).
public interface IRecognizer
{
    Task<string> RecognizeAsync(ReadOnlyMemory<float> samples, CancellationToken cancel);
}

/// Нарезка непрерывного звука на фразы по паузам.
public interface IPhraseSplitter
{
    /// Возвращает законченные фразы, если они появились после этого куска звука.
    IReadOnlyList<float[]> Push(ReadOnlySpan<float> samples);

    /// Конец звонка — отдать недоговорённое.
    float[]? Flush();
}

/// Голосовой отпечаток (WeSpeaker, 256 чисел) — для подписей «Собеседник N».
public interface ISpeakerEmbedder
{
    float[] Embed(ReadOnlySpan<float> samples);
}

/// Озвучка перевода вашей речи. Выдаёт звук с частотой SampleRate.
public interface ISynthesizer
{
    int SampleRate { get; }
    Task<float[]> SpeakAsync(string text, string voice, CancellationToken cancel);
}
