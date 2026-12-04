using System.Runtime.InteropServices;

namespace Parley.Audio;

/// Звук системы без Parley — 16 кГц моно для распознавания. Проверено на этапе 0 (spikes/RESULTS.md).
/// Звук системы без указанного дерева процессов (или только его):
/// ActivateAudioInterfaceAsync("VAD\Process_Loopback") + AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS.
/// Доступно с Windows 10 2004 (сборка 19041). Формат задаём сами — GetMixFormat тут не работает.
public sealed class SystemAudioCapture : ISystemAudioCapture
{
    public int SampleRate { get; }
    public int Channels { get; }
    public string Format { get; }

    private readonly IAudioClient _client;
    private readonly IAudioCaptureClient _capture;
    private readonly Thread _thread;
    private volatile bool _running;

    /// 16 кГц моно, float (-1..1). Приходит в потоке захвата.
    public event Action<float[]>? Chunk;

    private SystemAudioCapture(IAudioClient client, int sampleRate, int channels, string format)
    {
        _client = client;
        SampleRate = sampleRate;
        Channels = channels;
        Format = format;
        var iid = typeof(IAudioCaptureClient).GUID;
        Check(_client.GetService(ref iid, out var service), "GetService");
        _capture = (IAudioCaptureClient)service;
        _thread = new Thread(Pump) { IsBackground = true, Name = "process-loopback" };
    }

    /// exclude=true — всё, кроме дерева процессов pid; false — только оно.
    /// Создаётся в пуле потоков (MTA): из потока интерфейса (STA) IAudioClient не приводится — E_NOINTERFACE.
    /// Пользоваться объектом тоже нужно не из потока интерфейса.
    public static Task<SystemAudioCapture> CreateAsync() => Task.Run(() => CreateAsync(Environment.ProcessId, exclude: true));

    public static async Task<SystemAudioCapture> CreateAsync(int pid, bool exclude)
    {
        var client = await ActivateAsync(pid, exclude);
        // Сначала просим сразу 16 кГц моно с конвертацией системой; если нельзя — 48 кГц стерео.
        foreach (var (rate, channels, convert) in new[] { (16000, 1, true), (48000, 2, false) })
        {
            var format = WaveFormatEx.Pcm16(rate, channels);
            var flags = AUDCLNT_STREAMFLAGS_LOOPBACK | (convert ? AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY : 0);
            var hr = client.Initialize(0, flags, 2_000_000, 0, ref format, IntPtr.Zero);
            if (hr >= 0) return new SystemAudioCapture(client, rate, channels, $"{rate} Гц, {channels} кан., 16 бит{(convert ? ", конвертирует система" : "")}");
            Parley.Core.Log.Write($"capture: Initialize {rate} Hz/{channels} ch failed 0x{hr:X8}");
            if (Marshal.IsComObject(client)) Marshal.ReleaseComObject(client);
            client = await ActivateAsync(pid, exclude);
        }
        throw new InvalidOperationException("Не удалось инициализировать process loopback");
    }

    public void Start()
    {
        Check(_client.Start(), "Start");
        _running = true;
        _thread.Start();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        _thread.Join();
        _client.Stop();
    }

    private void Pump()
    {
        while (_running)
        {
            Thread.Sleep(10);
            while (_capture.GetNextPacketSize(out var frames) >= 0 && frames > 0)
            {
                Check(_capture.GetBuffer(out var data, out var count, out var flags, out _, out _), "GetBuffer");
                var samples = new float[count * Channels];
                if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) == 0)
                {
                    var shorts = new short[samples.Length];
                    Marshal.Copy(data, shorts, 0, shorts.Length);
                    for (var i = 0; i < shorts.Length; i++) samples[i] = shorts[i] / 32768f;
                }
                _capture.ReleaseBuffer(count);
                Chunk?.Invoke(SampleRate == 16000 && Channels == 1 ? samples : ToMono16k(samples));
            }
        }
    }

    /// Запасной путь, если система не конвертирует сама: 48 кГц стерео → 16 кГц моно (среднее по 3 кадрам).
    private float[] ToMono16k(float[] interleaved)
    {
        var frames = interleaved.Length / Channels;
        var step = SampleRate / 16000;
        var result = new float[frames / step];
        for (var i = 0; i < result.Length; i++)
        {
            float sum = 0;
            for (var f = 0; f < step; f++)
                for (var c = 0; c < Channels; c++) sum += interleaved[(i * step + f) * Channels + c];
            result[i] = sum / (step * Channels);
        }
        return result;
    }

    public void Dispose()
    {
        Stop();
        Marshal.ReleaseComObject(_capture);
        Marshal.ReleaseComObject(_client);
    }

    private static async Task<IAudioClient> ActivateAsync(int pid, bool exclude)
    {
        var parameters = new AUDIOCLIENT_ACTIVATION_PARAMS
        {
            ActivationType = 1, // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
            TargetProcessId = (uint)pid,
            ProcessLoopbackMode = exclude ? 1 : 0, // EXCLUDE_TARGET_PROCESS_TREE : INCLUDE_TARGET_PROCESS_TREE
        };
        var size = Marshal.SizeOf<AUDIOCLIENT_ACTIVATION_PARAMS>();
        var blob = Marshal.AllocHGlobal(size);
        var variant = Marshal.AllocHGlobal(Marshal.SizeOf<PROPVARIANT_BLOB>());
        try
        {
            Marshal.StructureToPtr(parameters, blob, false);
            Marshal.StructureToPtr(new PROPVARIANT_BLOB { vt = 65 /* VT_BLOB */, cbSize = (uint)size, pBlobData = blob }, variant, false);
            var handler = new Completion();
            var iid = typeof(IAudioClient).GUID;
            Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, variant, handler, out _), "ActivateAudioInterfaceAsync");
            return await handler.Task;
        }
        finally
        {
            Marshal.FreeHGlobal(variant);
            Marshal.FreeHGlobal(blob);
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException($"{what}: 0x{hr:X8}", hr);
    }

    private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
    private const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = 0x80000000;
    private const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;
    private const int AUDCLNT_BUFFERFLAGS_SILENT = 0x2;

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath, ref Guid riid, IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler, out IActivateAudioInterfaceAsyncOperation operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct AUDIOCLIENT_ACTIVATION_PARAMS
    {
        public int ActivationType;
        public uint TargetProcessId;
        public int ProcessLoopbackMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT_BLOB
    {
        public ushort vt, r1, r2, r3;
        public uint cbSize;
        public IntPtr pBlobData;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;

        public static WaveFormatEx Pcm16(int rate, int channels) => new()
        {
            wFormatTag = 1, nChannels = (ushort)channels, nSamplesPerSec = (uint)rate,
            nBlockAlign = (ushort)(channels * 2), nAvgBytesPerSec = (uint)(rate * channels * 2), wBitsPerSample = 16,
        };
    }

    private sealed class Completion : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        private readonly TaskCompletionSource<IAudioClient> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IAudioClient> Task => _done.Task;

        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
        {
            try
            {
                operation.GetActivateResult(out var hr, out var iface);
                if (hr < 0) _done.TrySetException(new COMException($"Активация process loopback: 0x{hr:X8}", hr));
                else _done.TrySetResult((IAudioClient)iface);
            }
            catch (Exception error) { _done.TrySetException(error); }
            return 0;
        }
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, ref WaveFormatEx format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out int flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
