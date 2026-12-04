Add-Type -Path (Get-ChildItem C:\Users\vladi\.nuget\packages\naudio.wasapi -Recurse -Filter NAudio.Wasapi.dll | Where-Object FullName -like '*netstandard*' | Select-Object -First 1).FullName -ErrorAction SilentlyContinue
Add-Type -Path (Get-ChildItem C:\Users\vladi\.nuget\packages\naudio.core -Recurse -Filter NAudio.Core.dll | Where-Object FullName -like '*netstandard*' | Select-Object -First 1).FullName -ErrorAction SilentlyContinue
$e = New-Object NAudio.CoreAudioApi.MMDeviceEnumerator
foreach ($d in $e.EnumerateAudioEndPoints([NAudio.CoreAudioApi.DataFlow]::Capture, [NAudio.CoreAudioApi.DeviceState]::Active)) {
  "{0}: громкость {1:P0}, mute {2}" -f $d.FriendlyName, $d.AudioEndpointVolume.MasterVolumeLevelScalar, $d.AudioEndpointVolume.Mute
}
