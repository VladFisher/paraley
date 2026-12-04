using NAudio.CoreAudioApi;

namespace Parley.Audio;

/// VB-CABLE: Parley пишет в устройство вывода «CABLE Input», звонок слушает микрофон «CABLE Output».
public static class VirtualCable
{
    public const string DownloadPage = "https://vb-audio.com/Cable/";

    /// Устройство вывода «CABLE Input (VB-Audio Virtual Cable)» или null, если кабель не установлен.
    public static MMDevice? FindOutput()
    {
        using var devices = new MMDeviceEnumerator();
        return devices
            .EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .FirstOrDefault(d => d.FriendlyName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsInstalled
    {
        get
        {
            using var device = FindOutput();
            return device is not null;
        }
    }
}
