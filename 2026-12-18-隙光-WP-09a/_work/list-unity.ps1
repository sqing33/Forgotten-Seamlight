Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'Unity.exe' } | ForEach-Object { "PID=" + $_.ProcessId + " START=" + $_.CreationDate + " CMD=" + $_.CommandLine }
$os = Get-CimInstance Win32_OperatingSystem
"FreeMB=" + [math]::Round($os.FreePhysicalMemory / 1024) + " TotalMB=" + [math]::Round($os.TotalVisibleMemorySize / 1024)
