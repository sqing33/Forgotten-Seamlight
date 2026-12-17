Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | ForEach-Object { Write-Output (($_.ProcessId, ($_.CommandLine -replace '\s+-[^ ]*$', '')) -join ' | ') }
