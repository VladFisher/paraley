[Console]::OutputEncoding = [Text.Encoding]::UTF8
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1; $env:DOTNET_NOLOGO = 1
$env:Path = "C:\Program Files\dotnet;" + $env:Path
Set-Location C:\Users\vladi\Work\parley
& dotnet @args 2>&1
"EXIT $LASTEXITCODE"
