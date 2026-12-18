Get-Process | Where-Object { $_.ProcessName -match 'Unity|Shards' } | Select-Object Id,ProcessName,WorkingSet64 | Format-Table -AutoSize | Out-String -Width 200
$os = Get-CimInstance Win32_OperatingSystem
Write-Output ('FreeMemMB=' + [math]::Round($os.FreePhysicalMemory / 1024))
Write-Output ('TotalMemMB=' + [math]::Round($os.TotalVisibleMemorySize / 1024))
