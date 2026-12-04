namespace Parley.Audio;

/// Источник звука: 16 кГц, моно, float. Chunk приходит в потоке захвата — обработчик должен быть быстрым.
public interface IAudioSource : IDisposable
{
    event Action<float[]>? Chunk;
    void Start();
    void Stop();
}

/// Этап 0–1. Звук системы без Parley: ActivateAudioInterfaceAsync с
/// AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS { TargetProcessId = свой PID,
/// ProcessLoopbackMode = EXCLUDE_TARGET_PROCESS_TREE }. Доступно с Windows 10 2004.
public interface ISystemAudioCapture : IAudioSource;

/// Этап 3. Микрофон пользователя (устройство по умолчанию для связи).
public interface IMicrophoneCapture : IAudioSource;

/// Этап 3. Вывод озвучки и (по настройке) микрофона в CABLE Input.
public interface ICableOutput : IDisposable
{
    void Play(float[] samples, int sampleRate);
    void StopSpeech();
    bool MicPassthrough { get; set; }
}
