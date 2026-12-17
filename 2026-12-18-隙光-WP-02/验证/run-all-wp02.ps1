$ErrorActionPreference = 'Continue'
$base = 'C:/Codes/roguelike-game/.worktrees/feat-auto-20261218-9cfcfc4c/artifacts/independent-runs-20261218-wp02'
$exe = 'C:/Codes/roguelike-game/.worktrees/feat-auto-20261218-9cfcfc4c/game/Build/Win64/Shards.exe'
$runner = 'C:/Codes/roguelike-game/.worktrees/feat-auto-20261218-9cfcfc4c/_work/run-pilot-wp02.ps1'
$lines = @()

& $runner -Exe $exe -OutDir (Join-Path $base 'resume-stop') -UserData (Join-Path $base 'resume-stop/userdata') -TimeoutSec 1000 -- -shardsGod -shardsSeed 3 -shardsPilot crossing-stop -shardsPilotDir (Join-Path $base 'resume-stop') -shardsTimeout 900
$lines += "resume-stop EXIT=$LASTEXITCODE"

& $runner -Exe $exe -OutDir (Join-Path $base 'resume-continue') -UserData (Join-Path $base 'resume-stop/userdata') -TimeoutSec 1000 -- -shardsGod -shardsSeed 3 -shardsPilot resume -shardsPilotDir (Join-Path $base 'resume-continue') -shardsTimeout 900 -shardsPilotFocusProbe 12
$lines += "resume-continue EXIT=$LASTEXITCODE"

& $runner -Exe $exe -OutDir (Join-Path $base 'crossing-death') -UserData (Join-Path $base 'crossing-death/userdata') -TimeoutSec 1000 -- -shardsGod -shardsSeed 3 -shardsPilot crossing-death -shardsPilotDir (Join-Path $base 'crossing-death') -shardsTimeout 900
$lines += "crossing-death EXIT=$LASTEXITCODE"

& $runner -Exe $exe -OutDir (Join-Path $base 'first-reenter') -UserData (Join-Path $base 'first-reenter/userdata') -TimeoutSec 200 -- -shardsSeed 3 -shardsPilot first-reenter -shardsPilotDir (Join-Path $base 'first-reenter') -shardsTimeout 110
$lines += "first-reenter EXIT=$LASTEXITCODE"

$lines | Set-Content -Encoding UTF8 (Join-Path $base 'summary.txt')
$lines -join '; '
