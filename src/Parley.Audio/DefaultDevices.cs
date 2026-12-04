using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Parley.Audio;

/// Устройства по умолчанию. Установщик VB-CABLE делает «CABLE Output» микрофоном по умолчанию —
/// тогда Discord, браузер и другие программы слышат тишину. Вернуть настоящий микрофон можно только
/// недокументированным IPolicyConfig (им пользуются все утилиты переключения звука в Windows 7–11).
public static class DefaultDevices
{
    public static AudioDevice? DefaultMicrophone()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return new AudioDevice(device.ID, device.FriendlyName);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public static bool DefaultMicrophoneIsCable() =>
        DefaultMicrophone()?.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase) == true;

    /// Сделать микрофон устройством по умолчанию — и для программ, и для связи.
    public static bool SetDefaultMicrophone(string id)
    {
        try
        {
            var config = (IPolicyConfig)new PolicyConfigClient();
            var ok = config.SetDefaultEndpoint(id, 0) >= 0 & config.SetDefaultEndpoint(id, 1) >= 0 & config.SetDefaultEndpoint(id, 2) >= 0;
            Marshal.ReleaseComObject(config);
            return ok;
        }
        catch (COMException)
        {
            return false;
        }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat(string id, int defaultFormat, IntPtr format);
        [PreserveSig] int ResetDeviceFormat(string id);
        [PreserveSig] int SetDeviceFormat(string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(string id, int defaultPeriod, IntPtr defaultValue, IntPtr minimum);
        [PreserveSig] int SetProcessingPeriod(string id, IntPtr period);
        [PreserveSig] int GetShareMode(string id, IntPtr mode);
        [PreserveSig] int SetShareMode(string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility(string id, int visible);
    }
}
