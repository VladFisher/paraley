$k = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
"user: " + (Get-ItemProperty $k -ErrorAction SilentlyContinue).Value
"desktop apps: " + (Get-ItemProperty "$k\NonPackaged" -ErrorAction SilentlyContinue).Value
"machine: " + (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone' -ErrorAction SilentlyContinue).Value
