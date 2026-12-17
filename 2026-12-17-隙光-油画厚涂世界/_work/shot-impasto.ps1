param(
  [Parameter(Mandatory=$true)][string]$Shot,
  [int]$Seed = 7,
  [string]$Scale = "",
  [Parameter(Mandatory=$true)][string]$OutDir
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Project = Join-Path $Root 'game'
$versionLine = Select-String -Path (Join-Path $Project 'ProjectSettings\ProjectVersion.txt') -Pattern '^m_EditorVersion:' | Select-Object -First 1
$version = ($versionLine.Line -replace '^m_EditorVersion:\s*', '').Trim()
$editor = $env:SHARDS_UNITY_EDITOR
if (-not $editor -or -not (Test-Path $editor)) { $editor = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe" }
if (-not (Test-Path $editor)) { throw "找不到 Unity 编辑器: $editor" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
$null = New-Item -ItemType Directory -Force $OutDir
$logDir = Join-Path $Root 'artifacts\unity'
$null = New-Item -ItemType Directory -Force $logDir
$tag = if ($Scale) { "scale$Scale" } else { 'default' }
$log = Join-Path $logDir "screenshot-$Shot-$tag.log"
if (Test-Path $log) { Remove-Item $log -Force }
$arguments = @('-batchmode', '-projectPath', $Project, '-logFile', $log,
  '-executeMethod', 'Shards.Editor.Screenshots.ScreenshotBatch.Run',
  '-shardsScreenshot', $Shot, '-shardsSeed', "$Seed", '-shardsScreenshotDir', $OutDir)
if ($Scale) { $arguments += @('-shardsRoomScale', $Scale) }
$process = Start-Process -FilePath $editor -ArgumentList $arguments -PassThru
if (-not $process.WaitForExit(600000)) { try { $process.Kill($true) } catch { }; throw "截图超时: $Shot" }
Write-Host "exit=$($process.ExitCode) shot=$Shot scale=$tag"
Select-String -Path $log -Pattern '^\[Shards\]\[Screenshot\]' -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_.Line.Trim() }
$image = Join-Path $OutDir "$Shot-seed$Seed.png"
Write-Host "image=$image exists=$(Test-Path $image)"
