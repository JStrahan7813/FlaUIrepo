# Runs filtered test scenarios in sequence, cleaning the desktop between them.
#
# -TestFilters / -TestListFile give one dotnet test process per test: full cleanup between every
# test, which is what the pipeline's "normal" run mode uses.
# -TestGroupFiles gives one dotnet test process per FILE, so the tests in a file share the
# Read&Write and host-app instances they launch (set RW_E2E_RUN_MODE=fast for that sharing to
# happen). That is the pipeline's "fast" run mode; cleanup then happens between groups only.

[CmdletBinding()]
param(
    [string]$TestProject = "tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj",
    [string]$RunSettings = "tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings",
    [string]$Configuration = "Release",
    [string]$CleanupScript = "scripts/clean-between-tests.ps1",
    [ValidateSet("minimal", "normal", "detailed", "diagnostic")]
    [string]$ConsoleVerbosity = "detailed",
    [string]$TestListFile,
    [string[]]$TestFilters,
    [string[]]$TestGroupFiles,
    [string[]]$AdditionalDotnetArgs,
    [bool]$TreatSkippedAsFailure = $true,
    [switch]$SkipBuild,
    [switch]$NoInitialCleanup,
    [switch]$StopOnFirstFailure,
    [switch]$ContinueOnError,
    [switch]$SkipInteractiveCheck
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$originalNativeErrorPreference = $null
if (Get-Variable -Name PSNativeCommandUseErrorActionPreference -ErrorAction SilentlyContinue) {
    $originalNativeErrorPreference = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
}

Write-Host "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] Starting test orchestrator" -ForegroundColor Cyan

function Assert-InteractiveDesktop {
    $sessionId = (Get-Process -Id $PID).SessionId
    $isInteractive = [Environment]::UserInteractive -and $sessionId -ne 0

    if (-not $isInteractive) {
        throw @"
UI automation tests require an interactive Windows desktop session (FlaUI/UIA).
Current session is non-interactive (SessionId=$sessionId, UserInteractive=$([Environment]::UserInteractive)).
Run the build agent interactively (autologon user) instead of as a background service account.
If you intentionally want to run anyway, pass -SkipInteractiveCheck.
"@
    }
}

if (-not $SkipInteractiveCheck) {
    Assert-InteractiveDesktop
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

function Resolve-RepoPath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$PathValue
    )

    if ([System.IO.Path]::IsPathRooted($PathValue)) {
        return (Resolve-Path $PathValue).Path
    }

    return (Resolve-Path (Join-Path $repoRoot $PathValue)).Path
}

function Invoke-ExternalPsScript {
    param(
        [Parameter(Mandatory = $true)]
        [string]$ScriptPath,
        [Parameter(Mandatory = $true)]
        [string]$DisplayName
    )

    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Running ${DisplayName}: $ScriptPath" -ForegroundColor Yellow

    $psExe = "powershell"
    $pwshCommand = Get-Command pwsh -ErrorAction SilentlyContinue
    if ($pwshCommand) {
        $psExe = "pwsh"
    }

    & $psExe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath
    if ($LASTEXITCODE -ne 0) {
        throw "$DisplayName failed with exit code $LASTEXITCODE"
    }
}

function Resolve-DotnetExecutable {
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCommand) {
        return $dotnetCommand.Source
    }

    $candidates = @()

    if ($env:DOTNET_ROOT) {
        $candidates += (Join-Path $env:DOTNET_ROOT "dotnet.exe")
    }

    $candidates += @(
        (Join-Path ${env:ProgramFiles} "dotnet\dotnet.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "dotnet\dotnet.exe")
    )

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    throw "dotnet CLI was not found. Ensure .NET SDK is installed and available on PATH, or set DOTNET_ROOT."
}

$resolvedTestProject = Resolve-RepoPath -PathValue $TestProject
$resolvedRunSettings = Resolve-RepoPath -PathValue $RunSettings
$resolvedCleanupScript = Resolve-RepoPath -PathValue $CleanupScript
$dotnetExe = Resolve-DotnetExecutable

# Default RW_E2E_RW_EXECUTABLE to the local build output if not already set.
if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    $defaultRwExePath = Join-Path $repoRoot "installers\RWBuildOutput\ReadAndWrite.exe"
    if (Test-Path $defaultRwExePath) {
        $env:RW_E2E_RW_EXECUTABLE = (Resolve-Path $defaultRwExePath).Path
    }
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is not set and build output was not found. Tests may skip if default install path is unavailable."
} else {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

if (-not $SkipBuild) {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Building test project ($Configuration) before running filtered tests..." -ForegroundColor Yellow
    & $dotnetExe build $resolvedTestProject -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed with exit code $LASTEXITCODE"
    }
}

function Read-FilterFile {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path
    )

    return @(Get-Content -Path $Path |
        ForEach-Object { $_.Trim() } |
        Where-Object { $_ -and -not $_.StartsWith("#") })
}

function New-TestRun {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [string[]]$Filters
    )

    return [PSCustomObject]@{
        Name = $Name
        # vstest ORs the clauses, so a whole group runs in one dotnet test process.
        Expression = (($Filters | ForEach-Object { "FullyQualifiedName~$_" }) -join "|")
    }
}

$runs = New-Object System.Collections.Generic.List[object]

if ($TestFilters) {
    foreach ($filter in $TestFilters) {
        if (-not [string]::IsNullOrWhiteSpace($filter)) {
            $runs.Add((New-TestRun -Name $filter.Trim() -Filters @($filter.Trim())))
        }
    }
}

if ($TestListFile) {
    $resolvedTestListFile = Resolve-RepoPath -PathValue $TestListFile
    foreach ($filter in @(Read-FilterFile -Path $resolvedTestListFile)) {
        $runs.Add((New-TestRun -Name $filter -Filters @($filter)))
    }
}

if ($TestGroupFiles) {
    foreach ($groupFile in $TestGroupFiles) {
        if ([string]::IsNullOrWhiteSpace($groupFile)) {
            continue
        }

        $resolvedGroupFile = Resolve-RepoPath -PathValue $groupFile
        # @() because a return unrolls: a one-line file would come back as a bare string, and
        # .Count on a string throws under StrictMode in Windows PowerShell 5.1.
        $groupFilters = @(Read-FilterFile -Path $resolvedGroupFile)
        if ($groupFilters.Count -eq 0) {
            throw "Test group file contains no test filters: $resolvedGroupFile"
        }

        $groupName = [System.IO.Path]::GetFileNameWithoutExtension($resolvedGroupFile)
        $runs.Add((New-TestRun -Name $groupName -Filters $groupFilters))
    }
}

if ($runs.Count -eq 0) {
    throw "No tests provided. Use -TestFilters, -TestListFile or -TestGroupFiles."
}

if (-not $NoInitialCleanup) {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Starting initial cleanup..." -ForegroundColor Yellow
    Invoke-ExternalPsScript -ScriptPath $resolvedCleanupScript -DisplayName "initial cleanup"
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Initial cleanup complete" -ForegroundColor Green
} else {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Skipping initial cleanup (-NoInitialCleanup flag set)" -ForegroundColor Cyan
}

$results = @()
$total = $runs.Count

for ($i = 0; $i -lt $total; $i++) {
    $run = $runs[$i]
    $testNumber = $i + 1
    $testStartTime = Get-Date

    Write-Host ""
    Write-Host "============================================" -ForegroundColor Cyan
    Write-Host "Run $testNumber/$total - $($run.Name) - $(Get-Date -Format 'HH:mm:ss')" -ForegroundColor Cyan
    Write-Host "Filter: $($run.Expression)" -ForegroundColor Cyan
    Write-Host "============================================" -ForegroundColor Cyan

    $dotnetArgs = @(
        "test",
        $resolvedTestProject,
        "--no-build",
        "-c", $Configuration,
        "--settings", $resolvedRunSettings,
        "--filter", $run.Expression,
        "--logger", "console;verbosity=$ConsoleVerbosity",
        "--logger", "trx"
    )

    if ($AdditionalDotnetArgs) {
        $dotnetArgs += $AdditionalDotnetArgs
    }

    $output = @()
    $savedPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        $output = & $dotnetExe @dotnetArgs 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $savedPreference
    }

    $output | ForEach-Object { Write-Host $_ }
    $outputText = ($output | Out-String)
    $hasSkippedTests = $outputText -match "Skipped:\s+[1-9]"
    $testEndTime = Get-Date
    $duration = $testEndTime - $testStartTime

    $passed = $exitCode -eq 0
    if ($TreatSkippedAsFailure -and $hasSkippedTests) {
        $passed = $false
    }

    $statusColor = if ($passed) { "Green" } else { "Red" }
    $statusText = if ($passed) { "PASSED" } else { "FAILED" }
    
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Run $testNumber $statusText (exit code: $exitCode, duration: $($duration.TotalSeconds)s)" -ForegroundColor $statusColor
    
    if ($hasSkippedTests) {
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] WARNING: Test has skipped tests" -ForegroundColor Yellow
    }

    $results += [PSCustomObject]@{
        Index = $testNumber
        Name = $run.Name
        ExitCode = $exitCode
        SkippedDetected = $hasSkippedTests
        Passed = $passed
        Duration = $duration.TotalSeconds
    }

    $failed = -not $passed
    $hasNextRun = $testNumber -lt $total

    if ($hasNextRun) {
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Running cleanup before next run..." -ForegroundColor Yellow
        Invoke-ExternalPsScript -ScriptPath $resolvedCleanupScript -DisplayName "between-run cleanup"
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Cleanup complete, ready for next run" -ForegroundColor Green
    }

    if ($failed -and $StopOnFirstFailure) {
        Write-Warning "[$(Get-Date -Format 'HH:mm:ss')] Stopping early because -StopOnFirstFailure is set."
        break
    }
}

Write-Host ""
Write-Host "============= Test Sequence Summary =============" -ForegroundColor Cyan
$results | Format-Table Index, Name, Passed, ExitCode, SkippedDetected, Duration -AutoSize

$failedCount = @($results | Where-Object { -not $_.Passed }).Count
$passedCount = @($results | Where-Object { $_.Passed }).Count
$totalDuration = ($results | Measure-Object Duration -Sum).Sum

Write-Host ""
Write-Host "Total runs: $total" -ForegroundColor Cyan
Write-Host "Passed: $passedCount" -ForegroundColor Green
Write-Host "Failed: $failedCount" -ForegroundColor $(if ($failedCount -gt 0) { "Red" } else { "Green" })
Write-Host "Total duration: $([Math]::Round($totalDuration, 2))s" -ForegroundColor Cyan
Write-Host "Finished at: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -ForegroundColor Cyan

if ($null -ne $originalNativeErrorPreference) {
    $PSNativeCommandUseErrorActionPreference = $originalNativeErrorPreference
}

if ($failedCount -gt 0 -and -not $ContinueOnError) {
    Write-Error "$failedCount run(s) failed. Use -ContinueOnError to ignore test failures."
    exit 1
}

if ($ContinueOnError -and $failedCount -gt 0) {
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Test(s) failed but -ContinueOnError flag is set, continuing..." -ForegroundColor Yellow
    if ($env:TF_BUILD -eq "True") {
        Write-Host "##vso[task.logissue type=warning]$failedCount run(s) failed in run-tests-with-cleanup.ps1"
        Write-Host "##vso[task.complete result=SucceededWithIssues;]$failedCount run(s) failed"
    }
}

exit 0
