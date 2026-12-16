Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | ForEach-Object { "$($_.ProcessId) :: $($_.CommandLine)" }
