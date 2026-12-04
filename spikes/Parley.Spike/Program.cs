using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SherpaOnnx;
using Parley.Spike;

Console.OutputEncoding = System.Text.Encoding.UTF8;

return args.FirstOrDefault() switch
{
    "devices" => Devices(),
    "asr" => Asr(args[1], args.Skip(2).Where((a, i) => !a.StartsWith("--") && !args[i + 1].StartsWith("--")).ToArray(),
                 int.Parse(Option("--threads") ?? "4"), Option("--provider") ?? "cpu"),
    "loopback" => await Loopback(double.Parse(args[1]), args[2], exclude: args.Contains("--exclude-self")),
    "play" => Play(args[1], Option("--device")),
    "tone" => Tone(Option("--device") ?? "CABLE Input", double.Parse(Option("--seconds") ?? "2")),
    "hook" => Hook(double.Parse(args[1])),
    "selftest" => await SelfExclusion(args[1]),
    "cabletest" => await CableTest(args[1], args[2]),
    "embed" => Embed(args[1], args.Skip(2).ToArray()),
    "record" => await Record(args[1], double.Parse(args[2]), args[3]),
    "clone" => Clone(args[1], args[2], args[3], args[4], args[5], string.Join(" ", args.Skip(6))),
    _ => Usage(),
};

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static int Usage()
{
    Console.WriteLine("""
        devices                                   звуковые устройства
        asr <model-dir> <wav...> [--threads N] [--provider cpu|cuda|directml]
        loopback <seconds> <out.wav> [--exclude-self]   звук системы (с --exclude-self — без этого процесса)
        play <wav> [--device имя]                 проиграть файл
        tone [--device "CABLE Input"] [--seconds 2]     тон 440 Гц в устройство
        hook <seconds>                            правый Ctrl через WH_KEYBOARD_LL
        """);
    return 2;
}

// ---------- устройства ----------
static int Devices()
{
    using var e = new MMDeviceEnumerator();
    foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
    {
        string? def = null;
        try { def = e.GetDefaultAudioEndpoint(flow, Role.Communications).ID; } catch (COMException) { }
        Console.WriteLine(flow == DataFlow.Render ? "Вывод:" : "Ввод:");
        foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            var f = d.AudioClient.MixFormat;
            Console.WriteLine($"  {(d.ID == def ? "*" : " ")} {d.FriendlyName}  [{f.SampleRate} Гц, {f.Channels} кан.]");
        }
    }
    return 0;
}

// ---------- распознавание ----------
static int Asr(string modelDir, string[] wavs, int threads, string provider)
{
    var config = new OfflineRecognizerConfig();
    config.FeatConfig.SampleRate = 16000;
    config.FeatConfig.FeatureDim = 80;
    config.ModelConfig.Transducer.Encoder = Path.Combine(modelDir, "encoder.int8.onnx");
    config.ModelConfig.Transducer.Decoder = Path.Combine(modelDir, "decoder.int8.onnx");
    config.ModelConfig.Transducer.Joiner = Path.Combine(modelDir, "joiner.int8.onnx");
    config.ModelConfig.Tokens = Path.Combine(modelDir, "tokens.txt");
    config.ModelConfig.ModelType = "nemo_transducer";
    config.ModelConfig.NumThreads = threads;
    config.ModelConfig.Provider = provider;
    config.DecodingMethod = "greedy_search";

    var load = Stopwatch.StartNew();
    using var recognizer = new OfflineRecognizer(config);
    Console.WriteLine($"Модель загружена за {load.Elapsed.TotalSeconds:F2} с ({provider}, потоков: {threads})");

    foreach (var wav in wavs)
    {
        var samples = ReadMono16k(wav);
        var seconds = samples.Length / 16000.0;
        string text = "";
        var times = new List<double>();
        for (var run = 0; run < 3; run++)
        {
            var sw = Stopwatch.StartNew();
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(16000, samples);
            recognizer.Decode(stream);
            text = stream.Result.Text;
            times.Add(sw.Elapsed.TotalSeconds);
        }
        Console.WriteLine($"{Path.GetFileName(wav)}: {seconds:F1} с звука → первый прогон {times[0]:F3} с, " +
                          $"дальше {times.Skip(1).Average():F3} с (RTF {times.Skip(1).Average() / seconds:F3})");
        Console.WriteLine($"  «{text.Trim()}»");
    }
    return 0;
}

static float[] ReadMono16k(string path)
{
    using var reader = new WaveFileReader(path);
    var provider = reader.ToSampleProvider();
    if (provider.WaveFormat.Channels > 1) provider = provider.ToMono();
    if (provider.WaveFormat.SampleRate != 16000)
        provider = new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(provider, 16000);
    var all = new List<float>();
    var buffer = new float[16000];
    int n;
    while ((n = provider.Read(buffer, 0, buffer.Length)) > 0) all.AddRange(buffer.AsSpan(0, n));
    return all.ToArray();
}

// ---------- звук системы ----------
static async Task<int> Loopback(double seconds, string output, bool exclude)
{
    if (exclude) return await ProcessLoopbackRecord(seconds, output);
    WasapiCapture capture = new WasapiLoopbackCapture();
    Console.WriteLine($"Захват: {(exclude ? "process loopback, без этого процесса" : "весь звук системы")}, формат {capture.WaveFormat}");

    using var writer = new WaveFileWriter(output, capture.WaveFormat);
    var bytesPerSecond = capture.WaveFormat.AverageBytesPerSecond;
    long total = 0;
    double peak = 0, sumSquares = 0;
    long count = 0;
    var second = 0;
    var done = new TaskCompletionSource();
    capture.DataAvailable += (_, e) =>
    {
        writer.Write(e.Buffer, 0, e.BytesRecorded);
        Measure(capture.WaveFormat, e.Buffer, e.BytesRecorded, ref peak, ref sumSquares, ref count);
        total += e.BytesRecorded;
        if (total / bytesPerSecond > second)
        {
            second = (int)(total / bytesPerSecond);
            var rms = count > 0 ? Math.Sqrt(sumSquares / count) : 0;
            Console.WriteLine($"  {second,3} с: пик {peak:F3}, RMS {rms:F4}");
            peak = 0; sumSquares = 0; count = 0;
        }
    };
    capture.RecordingStopped += (_, e) =>
    {
        if (e.Exception is not null) Console.WriteLine($"Остановлено с ошибкой: {e.Exception.Message}");
        done.TrySetResult();
    };
    capture.StartRecording();
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    capture.StopRecording();
    await done.Task;
    capture.Dispose();
    Console.WriteLine($"Записано {total / (double)bytesPerSecond:F1} с в {output}");
    return 0;
}

static async Task<int> ProcessLoopbackRecord(double seconds, string output)
{
    using var capture = await ProcessLoopback.CreateAsync(Environment.ProcessId, exclude: true);
    Console.WriteLine($"Захват: process loopback без этого процесса, {capture.Format}");
    var format = WaveFormat.CreateIeeeFloatWaveFormat(capture.SampleRate, capture.Channels);
    using var writer = new WaveFileWriter(output, format);
    var perSecond = capture.SampleRate * capture.Channels;
    long total = 0; var second = 0; double peak = 0, sum = 0; long count = 0;
    var started = DateTime.Now;
    capture.Data += samples =>
    {
        writer.WriteSamples(samples, 0, samples.Length);
        foreach (var x in samples) { var a = Math.Abs(x); if (a > peak) peak = a; sum += x * x; count++; }
        total += samples.Length;
        if (total / perSecond > second)
        {
            second = (int)(total / perSecond);
            Console.WriteLine($"  {second,3} с: пик {peak:F3}, RMS {(count > 0 ? Math.Sqrt(sum / count) : 0):F4}");
            peak = 0; sum = 0; count = 0;
        }
    };
    capture.Start();
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    capture.Stop();
    Console.WriteLine($"Записано {total / (double)perSecond:F1} с звука за {(DateTime.Now - started).TotalSeconds:F1} с в {output}");
    return 0;
}

// Этот процесс играет файл и одновременно пишет звук системы без себя: в записи должна быть тишина.
static async Task<int> SelfExclusion(string wav)
{
    using var capture = await ProcessLoopback.CreateAsync(Environment.ProcessId, exclude: true);
    double peak = 0;
    capture.Data += samples => { foreach (var x in samples) peak = Math.Max(peak, Math.Abs(x)); };
    capture.Start();
    var player = Task.Run(() => Play(wav, null));
    await player;
    await Task.Delay(500);
    capture.Stop();
    Console.WriteLine($"Свой звук в захвате: пик {peak:F4} — {(peak < 0.01 ? "исключён" : "НЕ исключён")}");
    return 0;
}

// Играем файл в «CABLE Input» и пишем «CABLE Output» — то, что услышит звонок. Задержка — по первому звуку.
static async Task<int> CableTest(string wav, string output)
{
    using var e = new MMDeviceEnumerator();
    var input = e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
        .FirstOrDefault(d => d.FriendlyName.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase));
    var render = FindRender("CABLE Input");
    if (input is null || render is null) { Console.WriteLine("VB-CABLE не найден"); return 1; }
    Console.WriteLine($"Вывод: {render.FriendlyName}\nЗапись: {input.FriendlyName} [{input.AudioClient.MixFormat}]");

    using var capture = new WasapiCapture(input, true, 20);
    using var writer = new WaveFileWriter(output, capture.WaveFormat);
    var sw = Stopwatch.StartNew();
    double playStarted = -1, heard = -1, peak = 0;
    capture.DataAvailable += (_, a) =>
    {
        writer.Write(a.Buffer, 0, a.BytesRecorded);
        double p = 0, s = 0; long n = 0;
        Measure(capture.WaveFormat, a.Buffer, a.BytesRecorded, ref p, ref s, ref n);
        peak = Math.Max(peak, p);
        if (heard < 0 && playStarted >= 0 && p > 0.01) heard = sw.Elapsed.TotalMilliseconds;
    };
    capture.StartRecording();
    await Task.Delay(500);

    using var reader = new WaveFileReader(wav);
    using var player = new WasapiOut(render, AudioClientShareMode.Shared, true, 30);
    player.Init(reader);
    playStarted = sw.Elapsed.TotalMilliseconds;
    player.Play();
    while (player.PlaybackState == PlaybackState.Playing) await Task.Delay(20);
    await Task.Delay(500);
    capture.StopRecording();
    await Task.Delay(200);
    Console.WriteLine($"Пик в CABLE Output: {peak:F3}; звук появился через {(heard < 0 ? double.NaN : heard - playStarted):F0} мс после Play()");
    return 0;
}

// Попарные косинусные расстояния голосовых отпечатков фраз.
static int Embed(string model, string[] wavs)
{
    using var extractor = new SpeakerEmbeddingExtractor(new SpeakerEmbeddingExtractorConfig { Model = model, NumThreads = 1, Provider = "cpu" });
    var embeddings = wavs.Select(w =>
    {
        using var stream = extractor.CreateStream();
        stream.AcceptWaveform(16000, ReadMono16k(w));
        stream.InputFinished();
        return extractor.Compute(stream);
    }).ToArray();
    Console.WriteLine($"{Path.GetFileName(model)}, dim {extractor.Dim}");
    Console.WriteLine("      " + string.Join(" ", wavs.Select(w => Path.GetFileNameWithoutExtension(w).PadLeft(5))));
    for (var i = 0; i < wavs.Length; i++)
    {
        var row = Enumerable.Range(0, wavs.Length).Select(j =>
        {
            double dot = 0, na = 0, nb = 0;
            for (var k = 0; k < embeddings[i].Length; k++) { dot += embeddings[i][k] * embeddings[j][k]; na += embeddings[i][k] * embeddings[i][k]; nb += embeddings[j][k] * embeddings[j][k]; }
            return (1 - dot / Math.Sqrt(na * nb)).ToString("F2").PadLeft(5);
        });
        Console.WriteLine(Path.GetFileNameWithoutExtension(wavs[i]).PadRight(6) + string.Join(" ", row));
    }
    return 0;
}

// Записать устройство ввода по части имени (например, «CABLE Output») в wav.
static async Task<int> Record(string name, double seconds, string output)
{
    using var e = new MMDeviceEnumerator();
    var device = e.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
        .FirstOrDefault(d => d.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase));
    if (device is null) { Console.WriteLine($"«{name}» не найдено"); return 1; }
    using var capture = new WasapiCapture(device, true, 20);
    using var writer = new WaveFileWriter(output, capture.WaveFormat);
    double peak = 0, p = 0, sq = 0; long n = 0;
    capture.DataAvailable += (_, a) => { writer.Write(a.Buffer, 0, a.BytesRecorded); p = 0; Measure(capture.WaveFormat, a.Buffer, a.BytesRecorded, ref p, ref sq, ref n); peak = Math.Max(peak, p); };
    capture.StartRecording();
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    capture.StopRecording();
    await Task.Delay(200);
    Console.WriteLine($"{device.FriendlyName}: {seconds} с, пик {peak:F3}");
    return 0;
}

// Клонирование голоса: образец (wav + его текст) → новая фраза этим голосом. kind — pocket или zipvoice.
static int Clone(string kind, string dir, string referenceWav, string referenceText, string output, string text)
{
    var config = new OfflineTtsConfig();
    config.Model.NumThreads = 4;
    config.Model.Provider = "cpu";
    if (kind == "pocket")
    {
        config.Model.Pocket.LmFlow = Path.Combine(dir, "lm_flow.int8.onnx");
        config.Model.Pocket.LmMain = Path.Combine(dir, "lm_main.int8.onnx");
        config.Model.Pocket.Encoder = Path.Combine(dir, "encoder.onnx");
        config.Model.Pocket.Decoder = Path.Combine(dir, "decoder.int8.onnx");
        config.Model.Pocket.TextConditioner = Path.Combine(dir, "text_conditioner.onnx");
        config.Model.Pocket.VocabJson = Path.Combine(dir, "vocab.json");
        config.Model.Pocket.TokenScoresJson = Path.Combine(dir, "token_scores.json");
    }
    else
    {
        config.Model.ZipVoice.Tokens = Path.Combine(dir, "tokens.txt");
        config.Model.ZipVoice.Encoder = Path.Combine(dir, "encoder.int8.onnx");
        config.Model.ZipVoice.Decoder = Path.Combine(dir, "decoder.int8.onnx");
        config.Model.ZipVoice.Vocoder = Path.Combine(Path.GetDirectoryName(dir)!, "vocos_24khz.onnx");
        config.Model.ZipVoice.DataDir = Path.Combine(dir, "espeak-ng-data");
        config.Model.ZipVoice.Lexicon = Path.Combine(dir, "lexicon.txt");
    }
    var load = Stopwatch.StartNew();
    using var tts = new OfflineTts(config);
    Console.WriteLine($"{kind}: загружена за {load.Elapsed.TotalSeconds:F2} с, {tts.SampleRate} Гц");
    var reference = ReadMono16k(referenceWav);
    if (File.Exists(referenceText)) referenceText = File.ReadAllText(referenceText).Trim();
    if (File.Exists(text)) text = File.ReadAllText(text).Trim();
    for (var run = 0; run < 2; run++)
    {
        var generation = new OfflineTtsGenerationConfig
        {
            ReferenceAudio = reference,
            ReferenceSampleRate = 16000,
            ReferenceText = referenceText,
            NumSteps = kind == "pocket" ? 0 : 4,
            Speed = 1.0f,
        };
        var sw = Stopwatch.StartNew();
        var audio = tts.GenerateWithConfig(text, generation, null!);
        var seconds = audio.NumSamples / (double)audio.SampleRate;
        Console.WriteLine($"  прогон {run + 1}: {seconds:F1} с звука за {sw.Elapsed.TotalSeconds:F2} с (RTF {sw.Elapsed.TotalSeconds / seconds:F2})");
        if (run == 1) audio.SaveToWaveFile(output);
    }
    return 0;
}

static void Measure(WaveFormat format, byte[] buffer, int bytes, ref double peak, ref double sumSquares, ref long count)
{
    if (format.Encoding == WaveFormatEncoding.IeeeFloat || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32))
    {
        var floats = MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, bytes));
        foreach (var s in floats) { var a = Math.Abs(s); if (a > peak) peak = a; sumSquares += s * s; count++; }
    }
    else if (format.BitsPerSample == 16)
    {
        var shorts = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, bytes));
        foreach (var v in shorts) { var s = v / 32768.0; var a = Math.Abs(s); if (a > peak) peak = a; sumSquares += s * s; count++; }
    }
}

// ---------- вывод ----------
static MMDevice? FindRender(string? name)
{
    using var e = new MMDeviceEnumerator();
    if (name is null) return e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
    return e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
        .FirstOrDefault(d => d.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase));
}

static int Play(string wav, string? device)
{
    var target = FindRender(device);
    if (target is null) { Console.WriteLine($"Устройство «{device}» не найдено"); return 1; }
    using var reader = new WaveFileReader(wav);
    using var output = new WasapiOut(target, AudioClientShareMode.Shared, true, 100);
    output.Init(reader);
    output.Play();
    Console.WriteLine($"Играю {Path.GetFileName(wav)} в «{target.FriendlyName}»");
    while (output.PlaybackState == PlaybackState.Playing) Thread.Sleep(50);
    return 0;
}

static int Tone(string device, double seconds)
{
    var target = FindRender(device);
    if (target is null) { Console.WriteLine($"Устройство «{device}» не найдено"); return 1; }
    var tone = new NAudio.Wave.SampleProviders.SignalGenerator(48000, 1) { Frequency = 440, Gain = 0.2 }
        .Take(TimeSpan.FromSeconds(seconds));
    var sw = Stopwatch.StartNew();
    using var output = new WasapiOut(target, AudioClientShareMode.Shared, true, 50);
    output.Init(tone);
    output.Play();
    Console.WriteLine($"Тон 440 Гц в «{target.FriendlyName}», запуск за {sw.ElapsedMilliseconds} мс");
    while (output.PlaybackState == PlaybackState.Playing) Thread.Sleep(20);
    return 0;
}

// ---------- клавиатура ----------
static int Hook(double seconds) => KeyboardSpike.Run(seconds);

static class KeyboardSpike
{
    // «Говорю» = правый Alt, удержанный в одиночку. Нажатие придерживаем; если пока он нажат пришла другая клавиша —
    // это сочетание (Alt+Tab, AltGr+буква): отдаём системе Alt и клавишу. Если Alt отпущен один — это была реплика,
    // в систему ничего не уходит, меню окна не открывается.
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    private const int VK_RMENU = 0xA5, VK_LCONTROL = 0xA2;
    private const uint LLKHF_EXTENDED = 0x01, LLKHF_INJECTED = 0x10;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;
    private static readonly IntPtr Marker = new(0x50524C59); // "PRLY" — наши программные нажатия

    private enum State { Idle, Pending, Talking, Combo }
    private static State _state;
    private static DateTime _down;
    private static uint _altGrCtrlTime;
    private static HookProc? _proc;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public KEYBDINPUT ki; public long pad; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? name);

    public static int Run(double seconds)
    {
        _proc = Callback;
        var hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) { Console.WriteLine($"Хук не поставлен, ошибка {Marshal.GetLastWin32Error()}"); return 1; }
        Console.WriteLine($"Слушаю {seconds} с. Удерживайте правый Alt (это «говорю»), пробуйте Alt+Tab, AltGr+буква,");
        Console.WriteLine("короткое нажатие правого Alt в Проводнике или Блокноте (меню не должно открываться), окно от администратора.");
        var until = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < until)
        {
            while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
            Thread.Sleep(5);
        }
        UnhookWindowsHookEx(hook);
        return 0;
    }

    private static string Where()
    {
        var hwnd = GetForegroundWindow();
        var title = new System.Text.StringBuilder(120);
        GetWindowText(hwnd, title, title.Capacity);
        var layout = (long)GetKeyboardLayout(GetWindowThreadProcessId(hwnd, out _)) & 0xFFFF;
        return $"«{title}», раскладка 0x{layout:X4}";
    }

    private static void Log(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");

    private static void SendAlt(bool up)
    {
        var input = new INPUT { type = 1, ki = new KEYBDINPUT { wVk = VK_RMENU, wScan = 0x38, dwFlags = KEYEVENTF_EXTENDEDKEY | (up ? KEYEVENTF_KEYUP : 0), dwExtraInfo = Marker } };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private static IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        if (k.extra == Marker) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        var msg = (int)wParam;
        var down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        var injected = (k.flags & LLKHF_INJECTED) != 0;

        // AltGr: система шлёт фальшивый левый Ctrl (scan 0x21D → 0x1D без EXTENDED) с тем же временем, что и правый Alt.
        if (k.vkCode == VK_LCONTROL && k.scanCode == 0x21D) { _altGrCtrlTime = k.time; }

        if (k.vkCode == VK_RMENU && !injected)
        {
            if (down)
            {
                if (_state == State.Idle)
                {
                    _state = State.Pending;
                    _down = DateTime.Now;
                    var altGr = k.time == _altGrCtrlTime;
                    Log($"правый Alt нажат{(altGr ? " (раскладка с AltGr)" : "")} — {Where()}");
                }
                return _state is State.Pending or State.Talking ? 1 : CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            }
            var held = (DateTime.Now - _down).TotalMilliseconds;
            var was = _state;
            _state = State.Idle;
            if (was == State.Combo) { Log($"правый Alt отпущен после сочетания"); return CallNextHookEx(IntPtr.Zero, code, wParam, lParam); }
            Log(held < 250 ? $"правый Alt: короткое нажатие {held:F0} мс — «стоп озвучки», в систему не ушло"
                           : $"правый Alt отпущен через {held:F0} мс — реплика «говорю», в систему не ушло");
            return 1;
        }

        if (down && _state is State.Pending or State.Talking && k.vkCode != VK_LCONTROL)
        {
            _state = State.Combo;
            SendAlt(up: false);
            Log($"сочетание: правый Alt + vk=0x{k.vkCode:X2} — отдаю системе");
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }
}
