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
[M]::SetCursorPos(790, 1252); Start-Sleep -Milliseconds 300
[M]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [M]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 800
& C:\Users\vladi\Work\shot-inner.ps1
Copy-Item C:\Users\vladi\Work\shot.png C:\Users\vladi\Work\shot-edit.png -Force
(New-Object -ComObject WScript.Shell).SendKeys("Emily{ENTER}")
Start-Sleep -Milliseconds 800
& C:\Users\vladi\Work\shot-inner.ps1
'@
& C:\Users\vladi\insession.ps1 -Name rename -Command $cmd
