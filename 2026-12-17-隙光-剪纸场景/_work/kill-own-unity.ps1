$mine = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -like '*feat-auto-20261217-b5946a93*' }
foreach ($p in $mine) {
    Write-Output ("killing " + $p.ProcessId)
    Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
}
