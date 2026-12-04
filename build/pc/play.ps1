# Проиграть wav-файлы в сеансе пользователя (их услышит захват Parley). Аргументы — имена из C:\Users\vladi\Work\audio
param([string]$Files, [string]$Device = "")
$names = $Files -split ","
$exe = (Get-ChildItem C:\Users\vladi\Work\parley\spikes\Parley.Spike\bin -Recurse -Filter Parley.Spike.exe | Select-Object -First 1).FullName
$lines = @("Start-Transcript C:\Users\vladi\Work\play.log -Force | Out-Null") + ($names | ForEach-Object { "& `"$exe`" play C:\Users\vladi\Work\audio\$_.wav $(if ($Device) { "--device $Device" }); Start-Sleep -Milliseconds 1500" }) + @("Stop-Transcript | Out-Null")
Set-Content C:\Users\vladi\Work\play-inner.ps1 ($lines -join "`n") -Encoding UTF8
$action = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\Users\vladi\Work\play-inner.ps1"
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName ParleyPlay -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName ParleyPlay
Start-Sleep 2
while ((Get-ScheduledTask ParleyPlay).State -eq 'Running') { Start-Sleep 1 }
Unregister-ScheduledTask -TaskName ParleyPlay -Confirm:$false
(Get-Content C:\Users\vladi\Work\play.log -Encoding UTF8 | Select-String "Играю|Exception" | ForEach-Object Line) -join "`n"
