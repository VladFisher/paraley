using System.Collections.Concurrent;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Parley.Core;

namespace Parley.Audio;

/// Вывод в «CABLE Input»: озвучка перевода плюс (по настройке) ваш микрофон, который глушится,
/// пока вы держите клавишу и пока звучит перевод. Нет кабеля — озвучка в динамиках, микрофона в кабеле нет.
public sealed class CableOutput : ICableOutput
{
    private readonly WasapiOut _out;
    private readonly Mixer _mixer;
    public bool HasCable { get; }
    public string DeviceName { get; }
    public int Rate => _mixer.WaveFormat.SampleRate;

    public CableOutput()
    {
        var device = VirtualCable.FindOutput();
        HasCable = device is not null;
        if (device is null)
        {
            using var devices = new MMDeviceEnumerator();
            device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Communications);
        }
        DeviceName = device.FriendlyName;
        var rate = device.AudioClient.MixFormat.SampleRate;
        _mixer = new Mixer(rate);
        _out = new WasapiOut(device, AudioClientShareMode.Shared, true, 40);
        _out.Init(_mixer);
        _out.Play();
        Log.Write($"cable: output to {(HasCable ? "CABLE Input" : "speakers (no VB-CABLE)")}, {rate} Hz");
    }

    /// Пусто — озвучка не звучит и не стоит в очереди.
    public bool IsSpeaking => _mixer.IsSpeaking;

    public bool MicPassthrough
    {
        get => _mixer.Passthrough;
        set => _mixer.Passthrough = value && HasCable;
    }

    /// Пока вы держите клавишу «говорю», ваш русский в кабель не идёт.
    public bool Recording
    {
        get => _mixer.Recording;
        set => _mixer.Recording = value;
    }

    /// Озвучка: в очередь; onStart — когда кусок начал звучать, onDone — когда отзвучал.
    public void Play(float[] samples, int sampleRate) => Play(samples, sampleRate, null, null);

    public void Play(float[] samples, int sampleRate, Action? onStart, Action? onDone) =>
        _mixer.Enqueue(Resample.Linear(samples, sampleRate, Rate), onStart, onDone);

    /// Звук микрофона (моно, частота микрофона) — для микрофона в кабель.
    public void FeedMicrophone(float[] mono, int sampleRate) => _mixer.FeedMic(Resample.Linear(mono, sampleRate, Rate));

    public void StopSpeech() => _mixer.Interrupt();

    public void Dispose()
    {
        _out.Stop();
        _out.Dispose();
    }

    /// Стерео float на частоте устройства. Микрофонный буфер держим не длиннее 150 мс, чтобы не копилась задержка.
    private sealed class Mixer(int rate) : ISampleProvider
    {
        private sealed record Item(float[] Samples, Action? OnStart, Action? OnDone);

        private readonly ConcurrentQueue<Item> _queue = new();
        private Item? _current;
        private int _position;
        private readonly Queue<float> _mic = new();
        private readonly Lock _micGate = new();
        private readonly int _micLimit = rate * 15 / 100;
        private volatile bool _interrupt;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
        public volatile bool Passthrough;
        public volatile bool Recording;
        public bool IsSpeaking => _current is not null || !_queue.IsEmpty;

        public void Enqueue(float[] samples, Action? onStart, Action? onDone) => _queue.Enqueue(new Item(samples, onStart, onDone));

        public void Interrupt() => _interrupt = true;

        public void FeedMic(float[] samples)
        {
            lock (_micGate)
            {
                foreach (var s in samples) _mic.Enqueue(s);
                while (_mic.Count > _micLimit) _mic.Dequeue();
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            if (_interrupt)
            {
                _interrupt = false;
                var done = _current;
                _current = null;
                while (_queue.TryDequeue(out var dropped)) dropped.OnDone?.Invoke();
                done?.OnDone?.Invoke();
            }
            var frames = count / 2;
            for (var i = 0; i < frames; i++)
            {
                float speech = 0;
                if (_current is null && _queue.TryDequeue(out var next))
                {
                    _current = next;
                    _position = 0;
                    next.OnStart?.Invoke();
                }
                if (_current is { } item)
                {
                    speech = item.Samples[_position++];
                    if (_position >= item.Samples.Length)
                    {
                        _current = null;
                        item.OnDone?.Invoke();
                    }
                }
                float mic = 0;
                lock (_micGate)
                {
                    if (_mic.Count > 0)
                    {
                        var m = _mic.Dequeue();
                        // Микрофон в кабель — только когда вы не держите клавишу и перевод не звучит.
                        if (Passthrough && !Recording && _current is null && _queue.IsEmpty) mic = m;
                    }
                }
                var value = Math.Clamp(speech + mic, -1f, 1f);
                buffer[offset + i * 2] = value;
                buffer[offset + i * 2 + 1] = value;
            }
            return frames * 2;
        }
    }
}
