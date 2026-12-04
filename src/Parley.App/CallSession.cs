using Parley.Core;

namespace Parley.App;

/// Синхронный перевод: включён или выключен. Пока каркас — сам захват, распознавание
/// и окно субтитров подключаются на этапе 1.
public sealed class CallSession
{
    public bool IsRunning { get; private set; }
    public event Action<bool>? StateChanged;

    public void Toggle()
    {
        if (IsRunning) Stop(); else Start();
    }

    public void Start()
    {
        if (IsRunning) return;
        IsRunning = true;
        Log.Write("call: start");
        StateChanged?.Invoke(true);
    }

    public void Stop()
    {
        if (!IsRunning) return;
        IsRunning = false;
        Log.Write("call: stop");
        StateChanged?.Invoke(false);
    }
}
