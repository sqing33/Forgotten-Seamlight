Get-CimInstance Win32_Process -Filter "name='Unity.exe'" | ForEach-Object {
  $cmd = $_.CommandLine
  if ($cmd.Length -gt 260) { $cmd = $cmd.Substring(0, 260) }
  Write-Output ("PID=" + $_.ProcessId + " CREATED=" + $_.CreationDate + " CMD=" + $cmd)
}