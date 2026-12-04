using System.Diagnostics;
using Parley.Core;

namespace Parley.Speech;

/// Модели в %LOCALAPPDATA%\Parley\Models: Parakeet (архив 487 МБ) и детектор речи Silero (2 МБ).
/// Скачиваются при первом включении перевода; архив распаковывает tar.exe из Windows.
public static class ModelStore
{
    public const string ParakeetName = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8";
    private const string Releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/";

    public static string ParakeetDir(string root) => Path.Combine(root, ParakeetName);
    public static string VadPath(string root) => Path.Combine(root, "silero_vad.onnx");
    public static string SpeakerPath(string root) => Path.Combine(root, "nemo_en_titanet_small.onnx");
    private const string SpeakerReleases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/";

    public static bool HasParakeet(string root) =>
        new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" }
            .All(f => File.Exists(Path.Combine(ParakeetDir(root), f)));

    public static bool IsReady(string root) => HasParakeet(root) && File.Exists(VadPath(root)) && File.Exists(SpeakerPath(root));

    /// progress получает строку для окна субтитров: «Скачиваю модель распознавания… 42%».
    public static async Task EnsureAsync(string root, HttpClient http, Action<string> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(root);
        if (!File.Exists(VadPath(root)))
        {
            progress("Скачиваю детектор речи…");
            await DownloadAsync(http, Releases + "silero_vad.onnx", VadPath(root), _ => { }, cancel);
        }
        if (!File.Exists(SpeakerPath(root)))
        {
            await DownloadAsync(http, SpeakerReleases + Path.GetFileName(SpeakerPath(root)), SpeakerPath(root),
                percent => progress($"Скачиваю модель голосов… {percent}%"), cancel);
        }
        if (HasParakeet(root)) return;

        var archive = Path.Combine(root, ParakeetName + ".tar.bz2");
        await DownloadAsync(http, Releases + ParakeetName + ".tar.bz2", archive,
            percent => progress($"Скачиваю модель распознавания… {percent}%"), cancel);
        progress("Распаковываю модель распознавания…");
        var tar = Process.Start(new ProcessStartInfo("tar.exe", $"-xjf \"{archive}\" -C \"{root}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("tar.exe не запустился");
        var errors = await tar.StandardError.ReadToEndAsync(cancel);
        await tar.WaitForExitAsync(cancel);
        File.Delete(archive);
        if (tar.ExitCode != 0 || !HasParakeet(root))
            throw new InvalidOperationException($"Модель не распаковалась: {errors.Trim()}");
        Log.Write("models: parakeet ready");
    }

    private const string TtsReleases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/";

    public static string VoiceDir(string root, string voiceId) => Path.Combine(root, "vits-piper-" + voiceId);

    public static bool HasVoice(string root, string voiceId) =>
        Directory.Exists(VoiceDir(root, voiceId)) && Directory.GetFiles(VoiceDir(root, voiceId), "*.onnx").Length > 0
        && File.Exists(Path.Combine(VoiceDir(root, voiceId), "tokens.txt"));

    /// Голос Piper (~67 МБ архив): скачать и распаковать при первом использовании.
    public static async Task EnsureVoiceAsync(string root, string voiceId, HttpClient http, Action<string> progress, CancellationToken cancel)
    {
        if (HasVoice(root, voiceId)) return;
        Directory.CreateDirectory(root);
        var name = "vits-piper-" + voiceId;
        var archive = Path.Combine(root, name + ".tar.bz2");
        await DownloadAsync(http, TtsReleases + name + ".tar.bz2", archive, percent => progress($"Скачиваю голос… {percent}%"), cancel);
        progress("Распаковываю голос…");
        await ExtractAsync(archive, root, cancel);
        if (!HasVoice(root, voiceId)) throw new InvalidOperationException("Голос не распаковался");
        Log.Write($"models: voice {voiceId} ready");
    }

    public static string CloneDir(string root) => Path.Combine(root, CloneSynthesizer.ModelName);

    public static bool HasClone(string root) => File.Exists(Path.Combine(CloneDir(root), "lm_main.int8.onnx"));

    /// Модель «Моего голоса» (Pocket TTS, архив 93 МБ).
    public static async Task EnsureCloneAsync(string root, HttpClient http, Action<string> progress, CancellationToken cancel)
    {
        if (HasClone(root)) return;
        Directory.CreateDirectory(root);
        var archive = Path.Combine(root, CloneSynthesizer.ModelName + ".tar.bz2");
        await DownloadAsync(http, TtsReleases + CloneSynthesizer.ModelName + ".tar.bz2", archive,
            percent => progress($"Скачиваю модель вашего голоса… {percent}%"), cancel);
        progress("Распаковываю модель вашего голоса…");
        await ExtractAsync(archive, root, cancel);
        if (!HasClone(root)) throw new InvalidOperationException("Модель вашего голоса не распаковалась");
        Log.Write("models: my voice model ready");
    }

    private static async Task ExtractAsync(string archive, string root, CancellationToken cancel)
    {
        var tar = Process.Start(new ProcessStartInfo("tar.exe", $"-xjf \"{archive}\" -C \"{root}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("tar.exe не запустился");
        var errors = await tar.StandardError.ReadToEndAsync(cancel);
        await tar.WaitForExitAsync(cancel);
        File.Delete(archive);
        if (tar.ExitCode != 0) throw new InvalidOperationException($"Архив не распаковался: {errors.Trim()}");
    }

    private static async Task DownloadAsync(HttpClient http, string url, string path, Action<int> percent, CancellationToken cancel)
    {
        var temp = path + ".part";
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? 0;
            await using var source = await response.Content.ReadAsStreamAsync(cancel);
            await using var target = File.Create(temp);
            var buffer = new byte[1 << 16];
            long done = 0;
            var last = -1;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                var now = total > 0 ? (int)(done * 100 / total) : 0;
                if (now != last) { last = now; percent(now); }
            }
        }
        File.Move(temp, path, overwrite: true);
        Log.Write($"models: downloaded {Path.GetFileName(path)}");
    }
}
