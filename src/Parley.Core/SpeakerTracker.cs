namespace Parley.Core;

/// Кто говорит: голосовые отпечатки фраз (NeMo TitaNet small, 192 числа) сравниваются с уже услышанными голосами.
/// Правила — как в Parakey, пороги — под TitaNet (замер этапа 2: один голос 0,05–0,17, короткое «Okay» до 0,42,
/// разные голоса 0,63–0,86; у WeSpeaker из sherpa-onnx разные женские голоса сливались на 0,29):
/// - новый собеседник — если ближайший голос дальше 0,5 по косинусу и фраза не короче 1,5 с;
/// - отпечаток уточняется только уверенной длинной фразой (≥ 2 с, расстояние < 0,3), чтобы не «уплывал» к соседу;
/// - короткая фраза (< 2,5 с: «Okay», «Yes») только узнаёт знакомый голос, до 0,55;
/// - запомненные голоса узнаются с первой фразы, их отпечаток в звонке не меняется.
public sealed class SpeakerTracker
{
    public const double SpeakerThreshold = 0.5;
    public const double ShortPhraseThreshold = 0.55;
    public const double UpdateThreshold = 0.3;
    public const double MinNewSpeakerSeconds = 1.5;
    public const double MinUpdateSeconds = 2.0;
    public const double ShortPhraseSeconds = 2.5;

    /// Кто сказал фразу: номер в звонке (с 1) и, если голос запомнен, его запись в книге.
    public sealed record Identity(int Number, Guid? Known, string? Name);

    private sealed class Voice(float[] embedding, Guid? known, string? name)
    {
        public float[] Embedding = embedding;
        public readonly Guid? Known = known;
        public readonly string? Name = name;
        public int Number; // 0 — запомненный голос ещё не звучал в этом звонке
        public int Updates = 1;
    }

    private readonly List<Voice> _voices = [];
    private int _nextNumber = 1;

    /// Новый звонок: голоса прошлого забываем, запомненные — узнаём с первой фразы.
    public void Reset(IEnumerable<KnownVoice> known)
    {
        _voices.Clear();
        _nextNumber = 1;
        foreach (var voice in known) _voices.Add(new Voice(Normalize(voice.Embedding), voice.Id, voice.Name));
    }

    /// null — голос не узнан (короткая фраза без знакомого голоса рядом).
    public Identity? Identify(float[] embedding, double seconds, Action<string>? log = null)
    {
        var e = Normalize(embedding);
        Voice? nearest = null;
        var distance = double.MaxValue;
        foreach (var voice in _voices)
        {
            var d = CosineDistance(e, voice.Embedding);
            if (d < distance) { distance = d; nearest = voice; }
        }

        if (seconds < ShortPhraseSeconds)
        {
            if (nearest is null || distance >= ShortPhraseThreshold)
            {
                log?.Invoke($"speakers: short {seconds:F1}s phrase, no match (nearest {Show(distance)})");
                return null;
            }
            log?.Invoke($"speakers: short {seconds:F1}s phrase -> {Number(nearest)} ({distance:F2})");
            return Who(nearest);
        }

        if (nearest is not null && distance < SpeakerThreshold)
        {
            if (nearest.Known is null && seconds >= MinUpdateSeconds && distance < UpdateThreshold)
            {
                // Скользящее среднее по уверенным фразам.
                nearest.Updates++;
                var weight = 1f / Math.Min(nearest.Updates, 10);
                for (var i = 0; i < e.Length; i++) nearest.Embedding[i] = nearest.Embedding[i] * (1 - weight) + e[i] * weight;
                nearest.Embedding = Normalize(nearest.Embedding);
            }
            log?.Invoke($"speakers: {seconds:F1}s phrase -> {Number(nearest)}{(nearest.Known is null ? "" : " (known)")} ({distance:F2})");
            return Who(nearest);
        }

        if (seconds < MinNewSpeakerSeconds)
        {
            log?.Invoke($"speakers: {seconds:F1}s phrase, no match (nearest {Show(distance)})");
            return null;
        }
        var added = new Voice(e, null, null);
        _voices.Add(added);
        log?.Invoke($"speakers: {seconds:F1}s phrase -> new {Number(added)} (nearest {Show(distance)})");
        return Who(added);
    }

    /// Текущий отпечаток собеседника — чтобы запомнить его голос.
    public float[]? EmbeddingOf(int number) => _voices.FirstOrDefault(v => v.Number == number)?.Embedding.ToArray();

    private int Number(Voice voice)
    {
        if (voice.Number == 0) voice.Number = _nextNumber++;
        return voice.Number;
    }

    private Identity Who(Voice voice) => new(Number(voice), voice.Known, voice.Name);

    private static string Show(double distance) => distance == double.MaxValue ? "none" : distance.ToString("F2");

    public static double CosineDistance(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return na == 0 || nb == 0 ? 1 : 1 - dot / Math.Sqrt(na * nb);
    }

    private static float[] Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v) sum += x * x;
        var norm = (float)Math.Sqrt(sum);
        return norm == 0 ? v.ToArray() : v.Select(x => x / norm).ToArray();
    }
}
