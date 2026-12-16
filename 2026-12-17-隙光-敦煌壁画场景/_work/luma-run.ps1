$root = Split-Path $PSScriptRoot -Parent
$root = Split-Path $root -Parent
$shots = Join-Path $root '2026-12-17-隙光-敦煌壁画场景/实拍'
$files = Get-ChildItem (Join-Path $shots '*.png') | ForEach-Object { $_.FullName }
& (Join-Path $PSScriptRoot 'luma.ps1') -Paths $files | Format-Table -AutoSize | Out-String -Width 200
