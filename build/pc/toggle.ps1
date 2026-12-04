# Нажать Ctrl+Alt+T на рабочем столе пользователя (через задачу в его сеансе).
Set-Content C:\Users\vladi\Work\toggle-inner.ps1 '(New-Object -ComObject WScript.Shell).SendKeys("^%t")' -Encoding UTF8
$action = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\Users\vladi\Work\toggle-inner.ps1"
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName ParleyToggle -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName ParleyToggle
Start-Sleep 3
Unregister-ScheduledTask -TaskName ParleyToggle -Confirm:$false
"TOGGLED"
