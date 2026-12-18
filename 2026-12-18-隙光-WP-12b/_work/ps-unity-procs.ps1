Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'Unity.exe' } | Select-Object ProcessId,CreationDate,CommandLine | Format-List
(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory
