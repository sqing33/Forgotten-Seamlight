$root = Split-Path $PSScriptRoot -Parent
$root = Split-Path $root -Parent
$files = Get-ChildItem (Join-Path $root 'artifacts/screenshots/dunhuang.*-seed7.png') | ForEach-Object { $_.FullName }
& (Join-Path $PSScriptRoot 'luma.ps1') -Paths $files | Format-Table -AutoSize | Out-String -Width 200
