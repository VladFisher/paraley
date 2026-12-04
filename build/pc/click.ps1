# Щёлкнуть мышью в точке экрана (физические пиксели) и сделать скриншот.
param([int]$X, [int]$Y, [int]$Wait = 1200)
$cmd = @"
Add-Type @'
using System; using System.Runtime.InteropServices;
public class M {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
}
'@
[M]::SetProcessDPIAware() | Out-Null
[M]::SetCursorPos($X, $Y); Start-Sleep -Milliseconds 200
[M]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60; [M]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds $Wait
& C:\Users\vladi\Work\shot-inner.ps1
"@
& C:\Users\vladi\insession.ps1 -Name click -Command $cmd
