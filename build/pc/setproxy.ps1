[Console]::OutputEncoding = [Text.Encoding]::UTF8
Get-Process Parley -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$f = "$env:LOCALAPPDATA\Parley\settings.json"
$s = Get-Content $f -Raw -Encoding UTF8
$s = $s -replace '"TranslationProxy":\s*"[^"]*"', '"TranslationProxy": "http://192.168.1.21:8899"'
if ($s -notmatch 'TranslationProxy') { $s = $s -replace '"OpenRouterModel"', "`"TranslationProxy`": `"http://192.168.1.21:8899`",`n  `"OpenRouterModel`"" }
Set-Content $f $s -Encoding UTF8 -NoNewline
Select-String -Path $f -Pattern 'TranslationProxy|Translation"|OpenRouterModel|HideFromScreenCapture' | % { $_.Line.Trim() }
$exe = "C:\Users\vladi\Work\parley\src\Parley.App\bin\x64\Debug\net10.0-windows10.0.19041.0\Parley.exe"
$action = New-ScheduledTaskAction -Execute $exe
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName ParleyDev -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName ParleyDev
Start-Sleep 3
Unregister-ScheduledTask -TaskName ParleyDev -Confirm:$false
"STARTED $((Get-Process Parley -ErrorAction SilentlyContinue).Id)"
