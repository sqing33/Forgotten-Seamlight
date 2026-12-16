#requires -Version 7.0
<#
.SYNOPSIS
    Shards 的 Unity 批处理入口:编译检查、EditMode / PlayMode 测试、资产生成、构建、冒烟启动、截图。

.DESCRIPTION
    所有批处理操作都从这里进(design.md D21)。脚本负责:
      - 按 game/ProjectSettings/ProjectVersion.txt 记录的版本定位编辑器;
      - 启动前检查工程是否被另一个 Unity 实例占用;
      - 把日志与结果写到 artifacts/ 下的固定位置;
      - 失败时返回非零退出码,并在日志里识别许可证错误给出提示;
      - 超时或被中断时结束它启动的进程,不留下 Unity 或游戏进程。

    退出码:0 成功;1 操作失败(编译错误、测试失败、构建失败等);2 用法错误;
            3 找不到编辑器;4 工程被占用;5 许可证问题;6 超时。

.EXAMPLE
    pwsh tools/unity.ps1 compile
    pwsh tools/unity.ps1 editmode -Assembly Shards.Core.Tests
    pwsh tools/unity.ps1 playmode -TestFilter TimeController
    pwsh tools/unity.ps1 generate
    pwsh tools/unity.ps1 build
    pwsh tools/unity.ps1 smoke
    pwsh tools/unity.ps1 screenshot -Shot calibration -Seed 7
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('help', 'compile', 'editmode', 'playmode', 'generate', 'build', 'smoke', 'screenshot')]
    [string]$Command = 'help',

    # editmode / playmode:只跑名称匹配的测试(Unity 的 -testFilter,分号分隔或正则)。
    [string]$TestFilter,

    # editmode / playmode:只跑这些测试程序集(分号分隔)。
    [string]$Assembly,

    # playmode:带图形设备运行(默认 -nographics)。
    [switch]$Graphics,

    # build:开发构建。
    [switch]$Development,

    # screenshot:随机种子。
    [int]$Seed = 1,

    # screenshot:要截的场景点 id。
    [string]$Shot = 'calibration',

    # screenshot:允许画面是纯色(默认把纯色图当作失败)。
    [switch]$AllowBlank,

    # 覆盖默认超时(秒)。
    [int]$TimeoutSeconds = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# 提示信息是中文;从非 UTF-8 的终端(例如 Git Bash)调用时也按 UTF-8 输出。
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = 'C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-fbe9cc90'
$ProjectPath = Join-Path $RepoRoot 'game'
$ArtifactsRoot = Join-Path $RepoRoot 'artifacts'
$LogDir = Join-Path $ArtifactsRoot 'unity'
$ScreenshotDir = Join-Path $ArtifactsRoot 'screenshots'
$BuildDir = Join-Path $ProjectPath 'Build\Win64'
$BuildExe = Join-Path $BuildDir 'Shards.exe'

$ExitOk = 0
$ExitFailed = 1
$ExitUsage = 2
$ExitNoEditor = 3
$ExitLocked = 4
$ExitLicense = 5
$ExitTimeout = 6

# 许可证失败时编辑器日志里会出现的句子(取自 6000.7.0f1 的编辑器二进制)。
# 注意:成功的日志里也会有 "Access token is unavailable; failed to update" 和
# "LicensingClient has failed validation; ignoring",它们不是失败,不能放进来。
$LicenseFailurePatterns = @(
    'No valid Unity Editor license found',
    'License activation has failed',
    'you must have an active license',
    'You must install the Unity Hub to manage your license',
    'Failed to launch LicensingClient',
    'No Licensing Client is listening, and none is launched',
    'Unable to connect to the Unity Licensing Client',
    'The connection with the Unity Licensing Client has been lost',
    'Failed to \w+ entitlement license'
)

function Write-Info([string]$Message) { Write-Host "[unity.ps1] $Message" }
function Write-Fail([string]$Message) { Write-Host "[unity.ps1] 失败:$Message" -ForegroundColor Red }

function Get-PinnedEditorVersion {
    $versionFile = Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt'
    if (-not (Test-Path $versionFile)) {
        Write-Fail "找不到 $versionFile,game/ 不是一个 Unity 工程。"
        exit $ExitUsage
    }
    $line = Get-Content $versionFile | Where-Object { $_ -match '^m_EditorVersion:\s*(\S+)' } | Select-Object -First 1
    if (-not $line) {
        Write-Fail "$versionFile 里没有 m_EditorVersion。"
        exit $ExitUsage
    }
    return ($line -replace '^m_EditorVersion:\s*', '').Trim()
}

function Get-EditorPath {
    $version = Get-PinnedEditorVersion
    $candidates = [System.Collections.Generic.List[string]]::new()
    if ($env:SHARDS_UNITY_EDITOR) { $candidates.Add($env:SHARDS_UNITY_EDITOR) }
    $candidates.Add((Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe"))
    $secondary = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
    if (Test-Path $secondary) {
        try {
            $secondaryRoot = Get-Content $secondary -Raw | ConvertFrom-Json
            if ($secondaryRoot) { $candidates.Add((Join-Path $secondaryRoot "$version\Editor\Unity.exe")) }
        }
        catch { }
    }
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }
    Write-Fail "找不到 Unity $version 的编辑器。已检查:"
    $candidates | ForEach-Object { Write-Host "    $_" }
    Write-Host '    请用 Unity Hub 安装该版本(含 Windows 构建支持),或把环境变量 SHARDS_UNITY_EDITOR 设为 Unity.exe 的完整路径。'
    exit $ExitNoEditor
}

function Assert-ProjectNotLocked {
    # Unity 打开工程期间会独占 Temp/UnityLockfile;进程崩溃后文件可能残留,但不再被占用。
    $lockFile = Join-Path $ProjectPath 'Temp\UnityLockfile'
    $locked = $false
    if (Test-Path $lockFile) {
        try {
            $stream = [System.IO.File]::Open($lockFile, 'Open', 'ReadWrite', 'None')
            $stream.Dispose()
        }
        catch [System.IO.IOException] { $locked = $true }
        catch [System.UnauthorizedAccessException] { $locked = $true }
    }

    $holders = @()
    try {
        $needle = $ProjectPath.TrimEnd('\').ToLowerInvariant()
        $holders = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction Stop |
                Where-Object { $_.CommandLine -and $_.CommandLine.ToLowerInvariant().Replace('/', '\').Contains($needle) })
    }
    catch { }

    if ($locked -or $holders.Count -gt 0) {
        Write-Fail "工程 $ProjectPath 正被另一个 Unity 实例占用,批处理模式不能同时打开它。"
        foreach ($holder in $holders) { Write-Host "    占用进程:Unity.exe (PID $($holder.ProcessId))" }
        Write-Host '    请先关闭打开着这个工程的 Unity 编辑器(或等另一个批处理任务结束)后重试。'
        exit $ExitLocked
    }
}

function Test-LicenseFailure([string]$LogPath) {
    if (-not (Test-Path $LogPath)) { return $false }
    $hits = @(Select-String -Path $LogPath -Pattern $LicenseFailurePatterns -ErrorAction SilentlyContinue | Select-Object -First 5)
    if ($hits.Count -eq 0) { return $false }
    Write-Host ''
    Write-Host '[unity.ps1] 【许可证问题】编辑器日志里出现了许可证错误:' -ForegroundColor Yellow
    $hits | ForEach-Object { Write-Host "    $($_.Line.Trim())" }
    Write-Host '    请打开 Unity Hub,确认已登录且许可证处于激活状态,保持 Hub 运行后重试。' -ForegroundColor Yellow
    Write-Host '    (批处理模式的许可证检查是连到 Hub 的许可证服务完成的。)' -ForegroundColor Yellow
    return $true
}

function Show-LogProblems([string]$LogPath) {
    if (-not (Test-Path $LogPath)) { return }
    $patterns = @('error CS\d+', 'Scripts have compiler errors', '^\[Shards\].*(失败|错误|ERROR)', 'Exception:', 'executeMethod .* could not be found', 'Aborting batchmode')
    $hits = @(Select-String -Path $LogPath -Pattern $patterns -ErrorAction SilentlyContinue |
            ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First 25)
    if ($hits.Count -gt 0) {
        Write-Host '[unity.ps1] 日志中的相关行:'
        $hits | ForEach-Object { Write-Host "    $_" }
    }
}

function Invoke-Process {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [int]$Timeout,
        [scriptblock]$StopWhen
    )
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($FilePath)
    $startInfo.UseShellExecute = $false
    # 编辑器和构建产物往标准输出写的启动噪声不需要;有用的内容都在 -logFile 指定的日志里。
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $startInfo.ArgumentList.Add($argument) }
    $process = [System.Diagnostics.Process]::Start($startInfo)
    $process.BeginOutputReadLine()
    $process.BeginErrorReadLine()
    $result = [pscustomobject]@{ ExitCode = -1; TimedOut = $false; Stopped = $false; Seconds = 0 }
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        while (-not $process.WaitForExit(500)) {
            if ($StopWhen -and (& $StopWhen)) {
                $result.Stopped = $true
                break
            }
            if ($watch.Elapsed.TotalSeconds -ge $Timeout) {
                $result.TimedOut = $true
                break
            }
        }
    }
    finally {
        # 无论超时、被要求停止还是脚本被中断,都不留下进程。
        if (-not $process.HasExited) {
            try { $process.Kill($true) } catch { }
            $null = $process.WaitForExit(15000)
        }
    }
    if ($process.HasExited -and -not $result.TimedOut -and -not $result.Stopped) { $result.ExitCode = $process.ExitCode }
    $result.Seconds = [int]$watch.Elapsed.TotalSeconds
    $process.Dispose()
    return $result
}

function Invoke-Unity {
    param(
        [string]$Name,
        [string[]]$Arguments,
        [int]$DefaultTimeout,
        [switch]$WithGraphics
    )
    $editor = Get-EditorPath
    Assert-ProjectNotLocked
    $null = New-Item -ItemType Directory -Force $LogDir
    $logPath = Join-Path $LogDir "$Name-comic.log"
    if (Test-Path $logPath) { Remove-Item $logPath -Force }

    $all = [System.Collections.Generic.List[string]]::new()
    $all.Add('-batchmode')
    if (-not $WithGraphics) { $all.Add('-nographics') }
    $all.AddRange([string[]]@('-projectPath', $ProjectPath, '-logFile', $logPath))
    $all.AddRange($Arguments)

    $timeout = if ($TimeoutSeconds -gt 0) { $TimeoutSeconds } else { $DefaultTimeout }
    Write-Info "${Name}:启动 Unity(日志 $logPath,超时 $timeout 秒)"
    $run = Invoke-Process -FilePath $editor -Arguments $all.ToArray() -Timeout $timeout
    Write-Info "${Name}:Unity 结束,退出码 $($run.ExitCode),用时 $($run.Seconds) 秒"

    if (Test-LicenseFailure $logPath) { exit $ExitLicense }
    if ($run.TimedOut) {
        Write-Fail "$Name 超过 $timeout 秒未结束,已终止 Unity。"
        Show-LogProblems $logPath
        exit $ExitTimeout
    }
    return [pscustomobject]@{ ExitCode = $run.ExitCode; LogPath = $logPath; Seconds = $run.Seconds }
}

function Complete-Simple([string]$Name, $Run) {
    $compileErrors = @(Select-String -Path $Run.LogPath -Pattern 'error CS\d+', 'Scripts have compiler errors' -ErrorAction SilentlyContinue)
    if ($Run.ExitCode -ne 0 -or $compileErrors.Count -gt 0) {
        Write-Fail "$Name 未通过(退出码 $($Run.ExitCode))。"
        Show-LogProblems $Run.LogPath
        exit $ExitFailed
    }
}

function Invoke-Tests([string]$Platform) {
    $name = $Platform.ToLowerInvariant()
    $resultsPath = Join-Path $LogDir "$name-results.xml"
    if (Test-Path $resultsPath) { Remove-Item $resultsPath -Force }
    # 注意:-runTests 不能和 -quit 一起用,测试跑完后编辑器自己退出。
    $arguments = [System.Collections.Generic.List[string]]::new()
    $arguments.AddRange([string[]]@('-runTests', '-testPlatform', $Platform, '-testResults', $resultsPath))
    if ($TestFilter) { $arguments.AddRange([string[]]@('-testFilter', $TestFilter)) }
    if ($Assembly) { $arguments.AddRange([string[]]@('-assemblyNames', $Assembly)) }

    $withGraphics = ($Platform -eq 'PlayMode') -and $Graphics
    $run = Invoke-Unity -Name $name -Arguments $arguments.ToArray() -DefaultTimeout 1800 -WithGraphics:$withGraphics

    if (-not (Test-Path $resultsPath)) {
        Write-Fail "$Platform 测试没有产出结果文件(退出码 $($run.ExitCode)),多半是编译错误或编辑器启动失败。"
        Show-LogProblems $run.LogPath
        exit $ExitFailed
    }

    [xml]$xml = Get-Content $resultsPath -Raw
    $root = $xml.'test-run'
    $total = [int]$root.total
    $passed = [int]$root.passed
    $failed = [int]$root.failed
    $skipped = [int]$root.skipped + [int]$root.inconclusive
    Write-Info "$Platform 测试:共 $total,通过 $passed,失败 $failed,跳过 $skipped(结果 $resultsPath)"
    foreach ($suite in $xml.SelectNodes("//test-suite[@type='Assembly']")) {
        Write-Host ("    {0}:共 {1},通过 {2},失败 {3}" -f $suite.name, $suite.total, $suite.passed, $suite.failed)
    }
    foreach ($case in @($xml.SelectNodes("//test-case[@result='Failed']")) | Select-Object -First 20) {
        $message = ''
        $messageNode = $case.SelectSingleNode('failure/message')
        if ($messageNode) { $message = ($messageNode.InnerText -split "`n")[0].Trim() }
        Write-Host "    失败:$($case.fullname) — $message" -ForegroundColor Red
    }

    if ($total -eq 0) {
        Write-Fail "$Platform 没有运行任何测试(过滤条件写错,或测试程序集没有编译进来)。"
        exit $ExitFailed
    }
    if ($failed -gt 0 -or $run.ExitCode -ne 0) {
        Write-Fail "$Platform 测试未通过(退出码 $($run.ExitCode))。"
        Show-LogProblems $run.LogPath
        exit $ExitFailed
    }
}

function Invoke-Build {
    $arguments = [System.Collections.Generic.List[string]]::new()
    $arguments.AddRange([string[]]@('-quit', '-buildTarget', 'win64', '-executeMethod', 'Shards.Editor.Build.BuildScript.BuildWindows64', '-shardsBuildOutput', $BuildExe))
    if ($Development) { $arguments.Add('-shardsDevelopmentBuild') }
    $run = Invoke-Unity -Name 'build' -Arguments $arguments.ToArray() -DefaultTimeout 3600
    Complete-Simple 'build' $run
    if (-not (Test-Path $BuildExe)) {
        Write-Fail "构建结束但没有找到 $BuildExe。"
        Show-LogProblems $run.LogPath
        exit $ExitFailed
    }
    $bytes = (Get-ChildItem $BuildDir -Recurse -File | Measure-Object Length -Sum).Sum
    Write-Info ("构建产物:{0}(目录共 {1:N1} MB)" -f $BuildExe, ($bytes / 1MB))
}

function Invoke-Smoke {
    # 启动独立构建,等它在日志里报告进入主菜单状态,检查日志无异常,然后关掉它。
    if (-not (Test-Path $BuildExe)) {
        Write-Fail "找不到 $BuildExe,请先运行 build。"
        exit $ExitFailed
    }
    $null = New-Item -ItemType Directory -Force $LogDir
    $logPath = Join-Path $LogDir 'smoke.log'
    if (Test-Path $logPath) { Remove-Item $logPath -Force }
    $timeout = if ($TimeoutSeconds -gt 0) { $TimeoutSeconds } else { 60 }
    $marker = '[Shards] Flow: None -> MainMenu'
    $playerArguments = @('-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720', '-logFile', $logPath)
    Write-Info "smoke:启动 $BuildExe(日志 $logPath,最长等待 $timeout 秒)"
    $state = @{ SeenAt = $null }
    $run = Invoke-Process -FilePath $BuildExe -Arguments $playerArguments -Timeout $timeout -StopWhen {
        if (-not $state.SeenAt) {
            if ((Test-Path $logPath) -and (Select-String -Path $logPath -SimpleMatch $marker -Quiet)) { $state.SeenAt = Get-Date }
            return $false
        }
        # 看到主菜单状态后再让它空转几秒,确认停得住、不报错。
        return ((Get-Date) - $state.SeenAt).TotalSeconds -ge 5
    }
    $problems = @()
    if (Test-Path $logPath) {
        $problems = @(Select-String -Path $logPath -Pattern 'Exception', '^Crash', 'NullReference', 'Shader error', 'is missing!' -ErrorAction SilentlyContinue |
                ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First 15)
    }
    if (-not $state.SeenAt) {
        Write-Fail "构建产物在 $timeout 秒内没有报告进入主菜单状态(退出码 $($run.ExitCode))。"
        $problems | ForEach-Object { Write-Host "    $_" }
        exit $ExitFailed
    }
    if ($problems.Count -gt 0) {
        Write-Fail '构建产物进入了主菜单状态,但日志里有异常:'
        $problems | ForEach-Object { Write-Host "    $_" }
        exit $ExitFailed
    }
    Write-Info 'smoke:构建产物独立启动并停在主菜单状态,日志无异常;进程已关闭。'
}

function Invoke-Screenshot {
    if ($Shot -notmatch '^[A-Za-z0-9_.-]+$') {
        Write-Fail "场景点 id 只能包含字母、数字、点、下划线和连字符:$Shot"
        exit $ExitUsage
    }
    $null = New-Item -ItemType Directory -Force $ScreenshotDir
    $imagePath = Join-Path $ScreenshotDir "$Shot-seed$Seed.png"
    if (Test-Path $imagePath) { Remove-Item $imagePath -Force }
    # 截图要真的渲染,所以不加 -nographics;也不加 -quit,由游戏内的截图流程在写完文件后退出编辑器。
    $arguments = @('-executeMethod', 'Shards.Editor.Screenshots.ScreenshotBatch.Run',
        '-shardsScreenshot', $Shot, '-shardsSeed', "$Seed", '-shardsScreenshotDir', $ScreenshotDir)
    $run = Invoke-Unity -Name 'screenshot' -Arguments $arguments -DefaultTimeout 600 -WithGraphics
    $report = @(Select-String -Path $run.LogPath -Pattern '^\[Shards\]\[Screenshot\]' -ErrorAction SilentlyContinue | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
    $report | ForEach-Object { Write-Host "    $_" }
    if ($run.ExitCode -ne 0 -or -not (Test-Path $imagePath)) {
        Write-Fail "截图未产出(退出码 $($run.ExitCode),期望文件 $imagePath)。"
        Show-LogProblems $run.LogPath
        exit $ExitFailed
    }
    if (-not $AllowBlank -and ($report | Where-Object { $_ -match 'uniform=True' })) {
        Write-Fail "截图是纯色画面(疑似黑屏):$imagePath。确实想要纯色图时加 -AllowBlank。"
        exit $ExitFailed
    }
    Write-Info "截图:$imagePath"
}

switch ($Command) {
    'help' {
        Get-Help $PSCommandPath -Detailed
        exit $ExitOk
    }
    'compile' {
        $run = Invoke-Unity -Name 'compile' -Arguments @('-quit') -DefaultTimeout 1800
        Complete-Simple 'compile' $run
        Write-Info '编译检查通过。'
    }
    'editmode' { Invoke-Tests 'EditMode' }
    'playmode' { Invoke-Tests 'PlayMode' }
    'generate' {
        $run = Invoke-Unity -Name 'generate' -Arguments @('-quit', '-executeMethod', 'Shards.Editor.Generation.GenerateAll.Run') -DefaultTimeout 1800
        Complete-Simple 'generate' $run
        Write-Info '资产生成完成(game/Assets/Generated/ 与工程设置)。'
    }
    'build' { Invoke-Build }
    'smoke' { Invoke-Smoke }
    'screenshot' { Invoke-Screenshot }
}
exit $ExitOk
