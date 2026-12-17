Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like "*b2b039a0*" } | ForEach-Object {
  $cmd = $_.CommandLine
  if ($cmd.Length -gt 200) { $cmd = $cmd.Substring(0, 200) }
  Write-Output ("PID=" + $_.ProcessId + " NAME=" + $_.Name + " CMD=" + $cmd)
}
Write-Output "---try-read---"
try { $fs = [System.IO.File]::Open("C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-b2b039a0\artifacts\unity\playmode.log", 'Open', 'Read', 'ReadWrite'); Write-Output ("OPENED " + $fs.Length); $fs.Close() } catch { Write-Output ("LOCKED: " + $_.Exception.Message) }