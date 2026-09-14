# Run the Word + Read&Write speech and two-colour highlight-tracking test.
#
# Types a passage into Word, clicks Play, and follows the tracking through Word COM: the sentence
# being read carries a highlight colour, the word being spoken is the Word selection inside it, and
# Stop clears both.
#
# THIS TEST MAKES AUDIBLE SOUND, and needs a voice plus an audio output device on the machine -
# neither is present on a stock cloud agent. If it fails on the tracking wait, the assertion message
# names the cause; scripts/prepMachine/check-tts-capability.ps1 gives the full picture.
#
# Sampling knobs, if the agent is slow or the voice is unusually fast:
#   RW_E2E_SPEECH_POLL_MS      (default 100)  how often the Word selection is sampled
#   RW_E2E_SPEECH_TIMEOUT_SEC  (default 45)   budget for speech to start and tracking to be seen

[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [ValidateSet("minimal", "normal", "detailed", "diagnostic")]
    [string]$ConsoleVerbosity = "detailed",

    [string]$TestFilter = "WordSpeechHighlightTests",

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

# Default RW_E2E_RW_EXECUTABLE to the local build output if not already set.
if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    $defaultRwExePath = Join-Path $PSScriptRoot "..\..\installers\RWBuildOutput\ReadAndWrite.exe"
    if (Test-Path $defaultRwExePath) {
        $env:RW_E2E_RW_EXECUTABLE = (Resolve-Path $defaultRwExePath).Path
    }
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is not set and build output was not found. Tests may skip if default install path is unavailable."
} else {
    Write-Host "RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

Write-Host "This test plays speech out loud." -ForegroundColor Yellow

# The final AI Eyes check reads a mid-speech screenshot, so it needs an OpenAI API key. Without one
# the test FAILS at that step; set RW_E2E_REQUIRE_AI_KEY=false to have it ignored instead.
if ([string]::IsNullOrWhiteSpace($env:gptKey) -and [string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) {
    Write-Warning "AI vision check: neither gptKey nor OPENAI_API_KEY is set - the test will fail at the vision step."
}

# Ensure Read&Write and Word are fully closed before the test launches them fresh.
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Closing stale Read&Write and Word processes" -ForegroundColor Cyan
Get-Process -Name "ReadAndWrite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "WINWORD"      -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 2

$testProject = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$runSettings = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.runsettings"

$testProjectAbsolute = (Resolve-Path $testProject).Path
$runSettingsAbsolute = (Resolve-Path $runSettings).Path

Write-Host "Running Word speech highlight test..."
Write-Host "Using dotnet  : $dotnetExe"
Write-Host "Test project  : $testProjectAbsolute"
Write-Host "Run settings  : $runSettingsAbsolute"
Write-Host "Configuration : $Configuration"
Write-Host "Filter        : $TestFilter"

if (-not $SkipBuild) {
    Write-Host ""
    Write-Host "============ Building Test Project ============" -ForegroundColor Cyan
    & $dotnetExe build $testProjectAbsolute -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Build failed" -ForegroundColor Red
        exit 1
    }
}

Write-Host ""
Write-Host "============ Running Tests ============" -ForegroundColor Cyan
& $dotnetExe test $testProjectAbsolute -c $Configuration --settings $runSettingsAbsolute `
    --filter "FullyQualifiedName~$TestFilter" --logger "console;verbosity=$ConsoleVerbosity" --no-build
$exitCode = $LASTEXITCODE
Write-Host "============ End Tests ============" -ForegroundColor Cyan
Write-Host ""

if ($exitCode -ne 0) {
    Write-Host "Tests failed" -ForegroundColor Red
    exit 1
}

Write-Host "Tests passed" -ForegroundColor Green
exit 0
