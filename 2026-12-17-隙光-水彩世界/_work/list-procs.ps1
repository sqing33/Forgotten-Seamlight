Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'pwsh|powershell|Unity|Shards|bash' } | ForEach-Object {
  $cmd = $_.CommandLine
  if ($cmd -eq $null) { $cmd = '' }
  if ($cmd.Length -gt 180) { $cmd = $cmd.Substring(0, 180) }
  Write-Output ("PID=" + $_.ProcessId + " NAME=" + $_.Name + " CMD=" + $cmd)
}