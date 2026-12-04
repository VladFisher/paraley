$cmd = @'
(New-Object -ComObject WScript.Shell).SendKeys("^%t")
Start-Sleep -Milliseconds 500
& C:\Users\vladi\Work\shot-inner.ps1
'@
& C:\Users\vladi\insession.ps1 -Name toggleshot -Command $cmd
