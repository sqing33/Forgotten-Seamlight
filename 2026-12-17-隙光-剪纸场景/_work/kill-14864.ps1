$p = Get-CimInstance Win32_Process -Filter 'ProcessId=14864'
if ($null -eq $p) { Write-Output 'gone'; return }
$r = $p | Invoke-CimMethod -MethodName Terminate
Write-Output ('Terminate ReturnValue=' + $r.ReturnValue)
Start-Sleep -Seconds 5
if (Get-Process -Id 14864 -ErrorAction SilentlyContinue) { Write-Output 'still alive' } else { Write-Output 'dead' }
