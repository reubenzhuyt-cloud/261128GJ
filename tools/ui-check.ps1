<#
.SYNOPSIS
    Runs the Unity UI acceptance harness in batch mode and exits non-zero on failure.

.DESCRIPTION
    Three stages, each its own Unity process:

      1. compile   - open the project and assert EditorUtility.scriptCompilationFailed is false.
      2. tests     - expedition test suites via PlayModeSuiteRunner (EditMode or PlayMode).
      3. capture   - UiScreenshotRunner writes p1.png / p2-top.png / p2-bottom.png / p3.png.

    The tests and capture entry points manage their own lifetime (they enter Play Mode and
    call EditorApplication.Exit themselves), so they are launched WITHOUT -quit. The compile
    probe does not need Play Mode and is launched with -quit.

    Every stage writes its full log under <OutDir>/logs/ so a failure is diagnosable without
    re-running.

.PARAMETER Stage
    all (default), compile, tests, or capture.

.PARAMETER TestMode
    playmode (default) or editmode. Only the tests stage uses it.

.PARAMETER OutDir
    PNG output directory. Defaults to <repo>/docs/evidence/ui.

.PARAMETER Width / Height
    Screenshot size. Defaults to 720x1560 (the 430x932 reference aspect).

.EXAMPLE
    pwsh -File tools/ui-check.ps1
    pwsh -File tools/ui-check.ps1 -Stage capture -OutDir E:\tmp\ui
    pwsh -File tools/ui-check.ps1 -ProjectPath E:\TempUnityCheck\proj -OutDir E:\TempUnityCheck\shots
#>
[CmdletBinding()]
param(
    [ValidateSet('all', 'compile', 'tests', 'capture')]
    [string]$Stage = 'all',

    [ValidateSet('playmode', 'editmode')]
    [string]$TestMode = 'playmode',

    [string]$OutDir,

    # 镜像工程路径覆盖。默认是仓库内的 Unity 工程；Unity 编辑器占用原工程时，
    # 同步一份副本到别处并用它跑 batchmode，避免和正在运行的编辑器抢锁。
    [string]$ProjectPath,

    [int]$Width = 720,
    [int]$Height = 1560,

    [int]$TimeoutSeconds = 2400
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = if ($ProjectPath) { $ProjectPath } else { Join-Path $repoRoot '261128GJ' }
$unity = 'D:\U3D\u3d\6000.5.5f1\Editor\Unity.exe'

if (-not (Test-Path $unity)) {
    Write-Error "Unity editor not found at $unity"
    exit 127
}
if (-not (Test-Path (Join-Path $projectPath 'Assets'))) {
    Write-Error "Unity project not found at $projectPath"
    exit 127
}
if (-not $OutDir) { $OutDir = Join-Path $repoRoot 'docs\evidence\ui' }

$logDir = Join-Path $OutDir 'logs'
New-Item -ItemType Directory -Force -Path $OutDir, $logDir | Out-Null

$failures = New-Object System.Collections.Generic.List[string]
$results = @()

function Invoke-UnityStage {
    param(
        [Parameter(Mandatory)][string]$Name,
        [string[]]$ExtraArgs = @(),
        [hashtable]$Environment = @{},
        [switch]$KeepRunning
    )

    $log = Join-Path $logDir "$Name.log"
    if (Test-Path $log) { Remove-Item $log -Force }

    $argv = @(
        '-batchmode',
        '-projectPath', $projectPath,
        '-logFile', $log
    ) + $ExtraArgs
    if (-not $KeepRunning) { $argv += '-quit' }

    foreach ($key in $Environment.Keys) {
        Set-Item -Path "Env:$key" -Value $Environment[$key]
    }

    Write-Host "==> $Name"
    Write-Host "    $unity $($argv -join ' ')"

    $start = Get-Date
    $process = Start-Process -FilePath $unity -ArgumentList $argv -PassThru -NoNewWindow
    $exited = $process.WaitForExit($TimeoutSeconds * 1000)
    $elapsed = (Get-Date) - $start

    foreach ($key in $Environment.Keys) {
        Remove-Item -Path "Env:$key" -ErrorAction SilentlyContinue
    }

    if (-not $exited) {
        try { $process.Kill() } catch { }
        Write-Warning "$Name timed out after $TimeoutSeconds s"
        return @{ Name = $Name; Code = 124; Log = $log; Elapsed = $elapsed }
    }

    $process.Refresh()
    $code = $process.ExitCode
    Write-Host ("    exit {0} in {1:n1}s" -f $code, $elapsed.TotalSeconds)
    return @{ Name = $Name; Code = $code; Log = $log; Elapsed = $elapsed }
}

function Show-LogTail {
    param([string]$Path, [int]$Lines = 40)
    if (-not (Test-Path $Path)) { return }
    $tail = Get-Content $Path -Tail $Lines -ErrorAction SilentlyContinue
    if ($tail) {
        Write-Host "---- $Path (tail) ----"
        $tail | ForEach-Object { Write-Host "    $_" }
    }
}

function Select-Marker {
    param([string]$Path, [string]$Pattern)
    if (-not (Test-Path $Path)) { return @() }
    return @(Select-String -Path $Path -Pattern $Pattern -ErrorAction SilentlyContinue |
        ForEach-Object { $_.Line.Trim() })
}

# ---------------------------------------------------------------- 1. compile
if ($Stage -in @('all', 'compile')) {
    $compile = Invoke-UnityStage -Name 'compile' -ExtraArgs @(
        '-executeMethod', 'ExpeditionAnew.EditorTools.CompileProbe.Run'
    )
    $results += $compile
    $markers = Select-Marker $compile.Log 'UI-CHECK COMPILE'
    if ($markers) { $markers | ForEach-Object { Write-Host "    $_" } }
    if ($compile.Code -ne 0) {
        $failures.Add("compile failed (exit $($compile.Code))")
        Show-LogTail $compile.Log 60
    }
}

# ---------------------------------------------------------------- 2. tests
if ($Stage -in @('all', 'tests')) {
    $resultFile = Join-Path $logDir "tests-$TestMode.txt"
    if (Test-Path $resultFile) { Remove-Item $resultFile -Force }

    $entry = if ($TestMode -eq 'editmode') {
        'ExpeditionAnew.EditorTools.PlayModeSuiteRunner.RunEditMode'
    } else {
        'ExpeditionAnew.EditorTools.PlayModeSuiteRunner.Run'
    }

    $tests = Invoke-UnityStage -Name "tests-$TestMode" -KeepRunning -ExtraArgs @(
        '-executeMethod', $entry
    ) -Environment @{
        'UI_CHECK_TEST_MODE'   = $TestMode
        'UI_CHECK_TEST_RESULT' = $resultFile
    }
    $results += $tests

    $summary = Select-Marker $tests.Log 'UI-CHECK TESTS|UI-CHECK FAILED-TEST'
    if (-not $summary -and (Test-Path $resultFile)) {
        $summary = @(Get-Content $resultFile | Where-Object { $_ -match 'UI-CHECK' })
    }
    if ($summary) { $summary | ForEach-Object { Write-Host "    $_" } }

    if ($tests.Code -ne 0) {
        $failures.Add("$TestMode tests failed (exit $($tests.Code))")
        Show-LogTail $tests.Log 80
    }
}

# ---------------------------------------------------------------- 3. capture
if ($Stage -in @('all', 'capture')) {
    $capture = Invoke-UnityStage -Name 'capture' -KeepRunning -ExtraArgs @(
        '-executeMethod', 'ExpeditionAnew.EditorTools.UiScreenshotRunner.Run'
    ) -Environment @{
        'UI_CHECK_OUT'    = $OutDir
        'UI_CHECK_WIDTH'  = "$Width"
        'UI_CHECK_HEIGHT' = "$Height"
    }
    $results += $capture

    $markers = Select-Marker $capture.Log 'UI-CHECK'
    if ($markers) { $markers | ForEach-Object { Write-Host "    $_" } }

    if ($capture.Code -ne 0) {
        $failures.Add("capture failed (exit $($capture.Code))")
        Show-LogTail $capture.Log 80
    }

    $expected = @('p1.png', 'p2-top.png', 'p2-bottom.png', 'p3.png')
    foreach ($name in $expected) {
        $path = Join-Path $OutDir $name
        if (Test-Path $path) {
            Write-Host ("    png {0} {1} bytes" -f $name, (Get-Item $path).Length)
        }
    }
    $missing = @($expected | Where-Object { -not (Test-Path (Join-Path $OutDir $_)) })
    if ($missing.Count -gt 0) {
        $failures.Add("missing screenshots: $($missing -join ', ')")
    }
}

# ---------------------------------------------------------------- summary
Write-Host ''
Write-Host 'UI-CHECK SUMMARY'
foreach ($result in $results) {
    Write-Host ("    {0,-16} exit {1} ({2:n1}s)" -f $result.Name, $result.Code, $result.Elapsed.TotalSeconds)
}

if ($failures.Count -gt 0) {
    Write-Host ''
    foreach ($failure in $failures) { Write-Host "UI-CHECK FAIL $failure" }
    exit 1
}

Write-Host ''
Write-Host "UI-CHECK PASS (stage=$Stage, out=$OutDir)"
exit 0
