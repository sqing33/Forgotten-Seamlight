$root = Split-Path $PSScriptRoot -Parent
$root = Split-Path $root -Parent
$p = Join-Path $root "2026-12-17-隙光-敦煌壁画场景/README.md"
$t = Get-Content $p -Raw -Encoding UTF8
$t = $t -replace '\\`', '`'
Set-Content -Path $p -Value $t -Encoding UTF8 -NoNewline
Write-Output "FIXED"
