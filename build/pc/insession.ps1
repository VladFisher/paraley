# Выполнить команду PowerShell в сеансе пользователя; вывод — в C:\Users\vladi\Work\insession-<имя>.log
param([string]$Name, [string]$Command, [switch]$NoWait)
$log = "C:\Users\vladi\Work\insession-$Name.log"
$inner = "C:\Users\vladi\Work\insession-$Name.ps1"
Set-Content $inner "[Console]::OutputEncoding=[Text.Encoding]::UTF8`n& { $Command } *> `"$log`"" -Encoding UTF8
$action = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File $inner"
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName "ParleyRun-$Name" -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName "ParleyRun-$Name"
if ($NoWait) { Start-Sleep 1; "STARTED $Name"; exit }
Start-Sleep 2
while ((Get-ScheduledTask "ParleyRun-$Name").State -eq 'Running') { Start-Sleep 1 }
Unregister-ScheduledTask -TaskName "ParleyRun-$Name" -Confirm:$false
Get-Content $log -Encoding UTF8
