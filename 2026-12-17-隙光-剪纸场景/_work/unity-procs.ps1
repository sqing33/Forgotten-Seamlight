$procs = Get-Process | Where-Object { $_.ProcessName -like '*nity*' }
foreach ($p in $procs) {
    $path = '?'
    try { $path = $p.MainModule.FileName } catch {}
    Write-Output (($p.Id, $p.ProcessName, $path) -join ' | ')
}
$log = 'C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-b5946a93\artifacts\unity\screenshot.log'
try {
    $fs = [System.IO.File]::Open($log, 'Open', 'ReadWrite', 'None')
    $fs.Close()
    Write-Output 'LOG-LOCK: free'
} catch {
    Write-Output ('LOG-LOCK: locked -> ' + $_.Exception.Message)
}
