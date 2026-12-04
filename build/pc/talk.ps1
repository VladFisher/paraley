# Проверка «говорю»: запись CABLE Output, зажать правый Alt, проиграть фразу в колонки (её слышит микрофон), отпустить.
param([string]$File = "ru5", [string]$Device = "MAG", [int]$Record = 14)
$sp = (Get-ChildItem C:\Users\vladi\Work\parley\spikes\Parley.Spike\bin -Recurse -Filter Parley.Spike.exe | Select-Object -First 1).FullName
$cmd = @"
Add-Type @'
using System; using System.Runtime.InteropServices;
public class K { [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra); }
'@
`$rec = Start-Process -FilePath '$sp' -ArgumentList 'record','CABLE Output','$Record','C:\Users\vladi\Work\audio\cable-out.wav' -PassThru -WindowStyle Hidden -RedirectStandardOutput C:\Users\vladi\Work\rec.log
Start-Sleep -Milliseconds 800
[K]::keybd_event(0xA5, 0x38, 1, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 300
& '$sp' play C:\Users\vladi\Work\audio\$File.wav --device $Device
Start-Sleep -Milliseconds 300
[K]::keybd_event(0xA5, 0x38, 3, [UIntPtr]::Zero)
`$rec.WaitForExit()
Get-Content C:\Users\vladi\Work\rec.log
"@
& C:\Users\vladi\insession.ps1 -Name talk -Command $cmd
