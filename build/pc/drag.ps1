$cmd = @'
Add-Type @"
using System; using System.Runtime.InteropServices;
public class M {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
}
"@
[M]::SetProcessDPIAware() | Out-Null
[M]::SetCursorPos(1100, 700); Start-Sleep -Milliseconds 300
[M]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 150
for ($y = 700; $y -le 1000; $y += 20) { [M]::SetCursorPos(1100, $y); Start-Sleep -Milliseconds 15 }
Start-Sleep -Milliseconds 150
[M]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 1200
& C:\Users\vladi\Work\shot-inner.ps1
'@
& C:\Users\vladi\insession.ps1 -Name drag -Command $cmd

cmd /c type %LOCALAPPDATA%\Parley\settings.json | findstr /C:"\"X\"" /C:"\"Y\""
