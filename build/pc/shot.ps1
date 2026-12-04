# Скриншот рабочего стола пользователя (через задачу в его сеансе) в C:\Users\vladi\Work\shot.png
$script = @'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System.Runtime.InteropServices; public class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
[Dpi]::SetProcessDPIAware() | Out-Null
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$bmp.Save("C:\Users\vladi\Work\shot.png", [System.Drawing.Imaging.ImageFormat]::Png)
'@
Set-Content C:\Users\vladi\Work\shot-inner.ps1 $script -Encoding UTF8
Remove-Item C:\Users\vladi\Work\shot.png -ErrorAction SilentlyContinue
$action = New-ScheduledTaskAction -Execute "conhost.exe" -Argument "--headless powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\Users\vladi\Work\shot-inner.ps1"
$principal = New-ScheduledTaskPrincipal -UserId "pc\vladi" -LogonType Interactive
Register-ScheduledTask -TaskName ParleyShot -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName ParleyShot
for ($i = 0; $i -lt 20 -and -not (Test-Path C:\Users\vladi\Work\shot.png); $i++) { Start-Sleep -Milliseconds 300 }
Start-Sleep -Milliseconds 500
Unregister-ScheduledTask -TaskName ParleyShot -Confirm:$false
if (Test-Path C:\Users\vladi\Work\shot.png) { "SHOT OK" } else { "NO SHOT" }
