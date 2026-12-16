Get-Process | Where-Object { $_.ProcessName -match 'Unity|Hub|Licens' } | Select-Object Id,ProcessName,StartTime | Format-Table -AutoSize | Out-String -Width 200
