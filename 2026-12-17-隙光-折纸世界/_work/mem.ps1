Get-CimInstance Win32_OperatingSystem | ForEach-Object { "FreeMB=" + [int]($_.FreePhysicalMemory/1024) + " TotalMB=" + [int]($_.TotalVisibleMemorySize/1024) }
Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | ForEach-Object {
  $cmd = $_.CommandLine
  $proj = ""
  if ($cmd -match 'worktrees\\([^\\]+)') { $proj = $Matches[1] }
  "pid=" + $_.ProcessId + " memMB=" + [int]($_.WorkingSetSize/1MB) + " proj=" + $proj
}
