namespace Parley.Core;

/// Образец «Моего голоса»: 16 кГц моно и текст, который в нём сказан. Хранится только на этом компьютере,
/// в %LOCALAPPDATA%\Parley\MyVoice (sample.pcm — float32, sample.txt — текст).
public sealed record MyVoiceSample(float[] Samples, string Text)
{
    /// Прочитать вслух по-английски — около 10 секунд: на образце такой длины сходство заметно лучше, чем на 4 с.
    public const string Script =
        "Hi, this is my voice. I'm testing how it sounds today. " +
        "Let's move the release to Friday and keep Thursday as a buffer for testing.";

    public const double MinSeconds = 4;
    public const double MaxSeconds = 20;

    public double Seconds => Samples.Length / 16000.0;

    private static string Dir => Path.Combine(AppPaths.Root, "MyVoice");
    private static string SamplesPath => Path.Combine(Dir, "sample.pcm");
    private static string TextPath => Path.Combine(Dir, "sample.txt");

    public static MyVoiceSample? Load()
    {
        try
        {
            if (!File.Exists(SamplesPath) || !File.Exists(TextPath)) return null;
            var bytes = File.ReadAllBytes(SamplesPath);
            var samples = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 4);
            return new MyVoiceSample(samples, File.ReadAllText(TextPath).Trim());
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var bytes = new byte[Samples.Length * 4];
        Buffer.BlockCopy(Samples, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(SamplesPath, bytes);
        File.WriteAllText(TextPath, Text);
    }

    public static void Delete()
    {
        if (Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true);
    }

    /// Обрезать тишину по краям (кадры по 20 мс, порог от пика, запас 150 мс) и выровнять громкость до 0,9.
    public static float[] Trim(float[] samples)
    {
        const int frame = 320, pad = 2400;
        if (samples.Length < frame) return samples;
        var peak = samples.Max(Math.Abs);
        if (peak <= 0) return [];
        var threshold = Math.Max(0.01f, peak * 0.06f);
        int first = -1, last = -1;
        for (var start = 0; start + frame <= samples.Length; start += frame)
        {
            double sum = 0;
            for (var i = start; i < start + frame; i++) sum += samples[i] * samples[i];
            if (Math.Sqrt(sum / frame) < threshold) continue;
            if (first < 0) first = start;
            last = start + frame;
        }
        if (first < 0) return [];
        first = Math.Max(0, first - pad);
        last = Math.Min(samples.Length, last + pad);
        var gain = 0.9f / peak;
        return samples[first..last].Select(s => s * gain).ToArray();
    }
}
