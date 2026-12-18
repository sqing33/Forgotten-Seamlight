Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | ForEach-Object { Write-Output ("PID=" + $_.ProcessId + " CMD=" + $_.CommandLine) }
$os = Get-CimInstance Win32_OperatingSystem
Write-Output ("FreeMemMB=" + [math]::Round($os.FreePhysicalMemory / 1024))
