[Console]::OutputEncoding = [Text.Encoding]::UTF8
$env:Path = "C:\Program Files\dotnet;" + $env:Path
$exe = "C:\Users\vladi\Work\parley\spikes\Parley.Spike\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\Parley.Spike.exe"
if (-not (Test-Path $exe)) { $exe = (Get-ChildItem C:\Users\vladi\Work\parley\spikes\Parley.Spike\bin -Recurse -Filter Parley.Spike.exe | Select-Object -First 1).FullName }
& $exe @args 2>&1
"EXIT $LASTEXITCODE"
