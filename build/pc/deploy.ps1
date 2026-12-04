# Пересобрать Parley и запустить на рабочем столе пользователя.
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1; $env:DOTNET_NOLOGO = 1
$env:Path = "C:\Program Files\dotnet;" + $env:Path
Set-Location C:\Users\vladi\Work\parley
Get-Process Parley -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
# Разработка: окно субтитров видно на скриншотах (иначе WDA_EXCLUDEFROMCAPTURE прячет его от проверки).
$settings = "$env:LOCALAPPDATA\Parley\settings.json"
if (Test-Path $settings) { (Get-Content $settings -Raw -Encoding UTF8) -replace '"HideFromScreenCapture": true', '"HideFromScreenCapture": false' | Set-Content $settings -Encoding UTF8 -NoNewline }
$out = dotnet build src/Parley.App -p:Platform=x64 -v q 2>&1
$errors = $out | Select-String -Pattern "error " | ForEach-Object { $_.Line -replace 'C:\\Users\\vladi\\Work\\parley\\', '' } | Sort-Object -Unique
$warnings = $out | Select-String -Pattern "warning " | ForEach-Object { $_.Line -replace 'C:\\Users\\vladi\\Work\\parley\\', '' } | Sort-Object -Unique
if ($LASTEXITCODE -ne 0) { "BUILD FAILED"; $errors; $warnings; exit 1 }
"BUILD OK"; $warnings
$exe = "C:\Users\vladi\Work\parley\src\Parley.App\bin\x64\Debug\net10.0-windows10.0.19041.0\Parley.exe"
$action = New-ScheduledTaskAction -Execute $exe
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName ParleyDev -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName ParleyDev
Start-Sleep 3
Unregister-ScheduledTask -TaskName ParleyDev -Confirm:$false
$p = Get-Process Parley -ErrorAction SilentlyContinue
if ($p) { "STARTED pid $($p.Id) session $($p.SessionId)" } else { "NOT STARTED" }
Get-Content "$env:LOCALAPPDATA\Parley\Logs\parley.log" -Tail 4 -Encoding UTF8
