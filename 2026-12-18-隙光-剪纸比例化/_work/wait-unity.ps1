param([int]$MaxTries = 24, [int]$SleepSeconds = 5, [int]$MaxUnity = 2, [int]$MinFreeMB = 2500)
for ($i = 0; $i -lt $MaxTries; $i++) {
    $unity = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'").Count
    $freeMB = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)
    Write-Output "try=$i unity=$unity freeMB=$freeMB"
    if ($unity -le $MaxUnity -and $freeMB -ge $MinFreeMB) { exit 0 }
    Start-Sleep -Seconds $SleepSeconds
}
exit 1
