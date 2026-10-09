# Run the Word + Read&Write Summaries test.
# Read&Write is launched by the test fixture; Summaries is opened by clicking its toolbar icon.
# Requires an English Workplace profile and WorkplaceSuite beside the Read&Write executable.
# In Azure, copyFixturesToAppData=true stages the existing UK Workplace fixtures when needed.

[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [ValidateSet("minimal", "normal", "detailed", "diagnostic")]
    [string]$ConsoleVerbosity = "detailed",

    [string]$TestFilter = "WordWorkplaceSuiteTests.Word_SelectText_SummariesToolbar_ProducesOutput",

    [switch]$SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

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

$dotnetExe = Resolve-DotnetExecutable

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    $defaultRwExePath = Join-Path $PSScriptRoot "..\..\installers\RWBuildOutput\ReadAndWrite.exe"
    if (Test-Path $defaultRwExePath) {
        $env:RW_E2E_RW_EXECUTABLE = (Resolve-Path $defaultRwExePath).Path
    }
}
if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is not set and build output was not found. The test will use the default install path if available."
} else {
    Write-Host "RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

# Start the toolbar, its standalone Summaries app and Word fresh in normal mode.
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Closing stale Read&Write, Workplace Suite and Word processes" -ForegroundColor Cyan
Get-Process -Name "ReadAndWrite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "Workplace Suite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "WINWORD" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 2

$testProject = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$runSettings = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.runsettings"
$testProjectAbsolute = (Resolve-Path $testProject).Path
$runSettingsAbsolute = (Resolve-Path $runSettings).Path

Write-Host "Running Word Summaries test..."
Write-Host "Using dotnet  : $dotnetExe"
Write-Host "Test project  : $testProjectAbsolute"
Write-Host "Run settings  : $runSettingsAbsolute"
Write-Host "Configuration : $Configuration"
Write-Host "Filter        : $TestFilter"

if (-not $SkipBuild) {
    & $dotnetExe build $testProjectAbsolute -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Build failed" -ForegroundColor Red
        exit 1
    }
}

$resultDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("rw-word-summaries-" + [Guid]::NewGuid().ToString("N"))
try {
    & $dotnetExe test $testProjectAbsolute -c $Configuration --settings $runSettingsAbsolute `
        --filter "FullyQualifiedName~$TestFilter" --logger "console;verbosity=$ConsoleVerbosity" `
        --logger "trx;LogFileName=summaries.trx" --results-directory $resultDirectory --no-build
    if ($LASTEXITCODE -ne 0) {
        throw "Word Summaries test execution failed with exit code $LASTEXITCODE."
    }

    $resultFile = Join-Path $resultDirectory "summaries.trx"
    if (-not (Test-Path -LiteralPath $resultFile)) {
        throw "No TRX results were produced; the Summaries scenario was not verified."
    }
    [xml]$results = Get-Content -LiteralPath $resultFile -Raw
    $testResults = @($results.SelectNodes("//*[local-name()='UnitTestResult']"))
    if ($testResults.Count -eq 0 -or @($testResults | Where-Object { $_.outcome -ne 'Passed' }).Count -gt 0) {
        throw "Every selected test must run and pass; skipped or missing tests are failures."
    }
    Write-Host "Tests passed ($($testResults.Count) executed)" -ForegroundColor Green
}
finally {
    # This directory is uniquely created for this invocation under the system temp directory.
    $resolvedTempRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $resolvedResultDirectory = [System.IO.Path]::GetFullPath($resultDirectory)
    if (-not $resolvedResultDirectory.StartsWith($resolvedTempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a results directory outside the system temp directory."
    }
    if (Test-Path -LiteralPath $resultDirectory) {
        Remove-Item -LiteralPath $resolvedResultDirectory -Recurse -Force
    }
}
exit 0
