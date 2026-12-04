using NAudio.CoreAudioApi;
using NAudio.Wave;
using Parley.Core;

namespace Parley.Audio;

/// Микрофон: моно float на частоте устройства (для кабеля) и 16 кГц (для распознавания).
public sealed class MicrophoneCapture : IMicrophoneCapture
{
    private readonly WasapiCapture _capture;
    public string Name { get; }
    public int DeviceRate { get; }

    /// 16 кГц моно — для распознавания.
    public event Action<float[]>? Chunk;
    /// Моно на частоте устройства — для микрофона в кабель.
    public event Action<float[]>? Raw;

    public MicrophoneCapture(MMDevice device)
    {
        Name = device.FriendlyName;
        _capture = new WasapiCapture(device, true, 20);
        DeviceRate = _capture.WaveFormat.SampleRate;
        _capture.DataAvailable += (_, e) =>
        {
            var mono = ToMono(_capture.WaveFormat, e.Buffer, e.BytesRecorded);
            Raw?.Invoke(mono);
            Chunk?.Invoke(Resample.Linear(mono, DeviceRate, 16000));
        };
        _capture.RecordingStopped += (_, e) =>
        {
            if (e.Exception is not null) Log.Write($"mic: stopped with {e.Exception.GetType().Name}: {e.Exception.Message}");
        };
    }

    public void Start() => _capture.StartRecording();
    public void Stop() => _capture.StopRecording();
    public void Dispose() => _capture.Dispose();

    private static float[] ToMono(WaveFormat format, byte[] buffer, int bytes)
    {
        var channels = format.Channels;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32))
        {
            var floats = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, bytes));
            var mono = new float[floats.Length / channels];
            for (var i = 0; i < mono.Length; i++)
            {
                float sum = 0;
                for (var c = 0; c < channels; c++) sum += floats[i * channels + c];
                mono[i] = sum / channels;
            }
            return mono;
        }
        var shorts = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, bytes));
        var result = new float[shorts.Length / channels];
        for (var i = 0; i < result.Length; i++)
        {
            float sum = 0;
            for (var c = 0; c < channels; c++) sum += shorts[i * channels + c] / 32768f;
            result[i] = sum / channels;
        }
        return result;
    }
}
