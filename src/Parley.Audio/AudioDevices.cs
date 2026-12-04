using NAudio.CoreAudioApi;

namespace Parley.Audio;

public sealed record AudioDevice(string Id, string Name);

public static class AudioDevices
{
    /// Микрофоны, кроме виртуального кабеля (его выход — то, что слышит звонок, а не вы).
    public static IReadOnlyList<AudioDevice> Microphones()
    {
        using var devices = new MMDeviceEnumerator();
        return devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Where(d => !IsVirtualCable(d.FriendlyName))
            .Select(d => new AudioDevice(d.ID, d.FriendlyName))
            .ToList();
    }

    /// Выбранный микрофон, если он подключён; иначе микрофон для связи по умолчанию — но не CABLE Output
    /// (установщик VB-CABLE делает его микрофоном по умолчанию, и Parley слушал бы сам себя);
    /// иначе первый настоящий; Steam Streaming Microphone — в последнюю очередь.
    public static MMDevice? PickMicrophone(string preferredId)
    {
        using var devices = new MMDeviceEnumerator();
        var all = devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).ToList();
        var chosen = all.FirstOrDefault(d => d.ID == preferredId);
        if (chosen is null)
        {
            try
            {
                var fallback = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                if (!IsVirtualCable(fallback.FriendlyName)) chosen = all.FirstOrDefault(d => d.ID == fallback.ID);
            }
            catch (System.Runtime.InteropServices.COMException) { }
        }
        chosen ??= all.Where(d => !IsVirtualCable(d.FriendlyName))
            .OrderBy(d => d.FriendlyName.Contains("Steam", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();
        foreach (var device in all.Where(d => d != chosen)) device.Dispose();
        return chosen;
    }

    private static bool IsVirtualCable(string name) =>
        name.Contains("CABLE", StringComparison.OrdinalIgnoreCase) || name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase);
}

/// Пересчёт частоты линейной интерполяцией — для речи этого достаточно.
public static class Resample
{
    public static float[] Linear(float[] input, int from, int to)
    {
        if (from == to || input.Length == 0) return input;
        var length = (int)((long)input.Length * to / from);
        var output = new float[length];
        var step = (double)from / to;
        for (var i = 0; i < length; i++)
        {
            var position = i * step;
            var index = (int)position;
            var fraction = (float)(position - index);
            var a = input[Math.Min(index, input.Length - 1)];
            var b = input[Math.Min(index + 1, input.Length - 1)];
            output[i] = a + (b - a) * fraction;
        }
        return output;
    }
}
