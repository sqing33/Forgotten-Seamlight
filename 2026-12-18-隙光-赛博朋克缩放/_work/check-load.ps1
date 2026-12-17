$c = @(Get-Process Unity -ErrorAction SilentlyContinue).Count
$os = Get-CimInstance Win32_OperatingSystem
$free = [math]::Round($os.FreePhysicalMemory / 1048576, 2)
Write-Output "$c $free"
