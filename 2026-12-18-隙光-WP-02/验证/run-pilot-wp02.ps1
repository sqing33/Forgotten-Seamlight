param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$OutDir,
    [Parameter(Mandatory=$true)][string]$UserData,
    [int]$TimeoutSec = 900,
    [Parameter(ValueFromRemainingArguments=$true)][string[]]$Rest
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
New-Item -ItemType Directory -Force -Path $UserData | Out-Null
$log = Join-Path $OutDir 'player.log'
$arguments = @('-screen-fullscreen','0','-screen-width','1024','-screen-height','576','-logFile',$log,'-shardsUserDataDir',$UserData) + $Rest
$p = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
$timedOut = $false
if (-not $p.WaitForExit($TimeoutSec * 1000)) {
    $timedOut = $true
    try { $p.Kill() } catch { }
}
$code = if ($timedOut) { 124 } else { $p.ExitCode }
$lines = @("EXE=$Exe", "OUTDIR=$OutDir", "USERDATA=$UserData", "ARGS=$($arguments -join ' ')")
if ($timedOut) { $lines += 'TIMEOUT' }
$lines += "EXITCODE=$code"
$lines | Set-Content -Encoding UTF8 (Join-Path $OutDir 'runner-output.txt')
Write-Host ("EXITCODE=" + $code)
exit $code
