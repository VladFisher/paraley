Get-Process Parley -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500
$f = "$env:LOCALAPPDATA\Parley\settings.json"
$s = Get-Content $f -Raw -Encoding UTF8
if ($s -match '"MyVoice"') { $s = $s -replace '"MyVoice":\s*(true|false)', '"MyVoice": true' } else { $s = $s -replace '"VoiceGender"', "`"MyVoice`": true,`n  `"VoiceGender`"" }
$s = $s -replace '"VoiceLanguage":\s*"[A-Za-z]+"', '"VoiceLanguage": "English"'
Set-Content $f $s -Encoding UTF8 -NoNewline
Select-String -Path $f -Pattern 'MyVoice|VoiceLanguage|VoiceGender' | % { $_.Line.Trim() }
