$os = Get-CimInstance Win32_OperatingSystem
"FreeMB=" + [math]::Round($os.FreePhysicalMemory / 1024) + "/" + [math]::Round($os.TotalVisibleMemorySize / 1024)
$procs = Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'Unity|Shards' }
"UnityLikeProcs=" + @($procs).Count
$procs | ForEach-Object { "{0} {1} {2}" -f $_.ProcessId, $_.Name, $_.CommandLine }
