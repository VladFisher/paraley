# Сборка установщика Parley (Velopack). Запуск на Windows из корня репозитория:
#   powershell -ExecutionPolicy Bypass -File build\pack.ps1 -Version 0.1.0
# Результат — build\releases\ParleyApp-win-Setup.exe и пакеты для обновлений.
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    dotnet tool install -g vpk --version 1.2.161
    $env:Path += ";$env:USERPROFILE\.dotnet\tools"
}

$publish = Join-Path $root "build\publish"
Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src/Parley.App -c Release -r win-x64 --self-contained -p:Platform=x64 -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Id установки — ParleyApp: Velopack ставит в %LOCALAPPDATA%\<id> и при удалении стирает эту папку,
# а данные Parley (модели, звонки, голоса) живут в %LOCALAPPDATA%\Parley и должны пережить переустановку.
vpk pack --packId ParleyApp --packVersion $Version --packDir $publish --mainExe Parley.exe `
    --packTitle Parley --packAuthors Parley --icon src\Parley.App\Assets\parley.ico --outputDir build\releases
if ($LASTEXITCODE -ne 0) { throw "vpk pack failed" }
Get-ChildItem build\releases | Format-Table Name, @{ n = "МБ"; e = { [math]::Round($_.Length / 1MB, 1) } } -AutoSize
