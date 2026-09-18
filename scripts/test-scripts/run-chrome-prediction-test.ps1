# Run the Chrome + Read&Write Prediction tests.
#
# Both scenarios type a part-typed word into a <textarea id="prediction-input"> on a deterministic
# localhost test page as real keystrokes, read the Read&Write Prediction panel, and accept a
# suggestion - one by clicking it, one by pressing its function key.
#
# The localhost test page is served by an HttpListener started inside the test itself, so no
# external web service is required.
#
# The tests live in ChromePredictionTests; the default filter matches both scenarios by their
# "Chrome_TypePartialWord_" name prefix.
#
# The Prediction feature must be enabled in the staged settings profile. Check before blaming a
# selector:
#   Select-Xml "$env:APPDATA\Texthelp\ReadAndWrite\12\RWSettings.xml" `
#       -XPath '//AppBar/FeatureItem[@FeatureName="Prediction"]' |
#       ForEach-Object { $_.Node.FeatureStatus }
# UK_Exam_RWSettings.xml turns Prediction off.

[CmdletBinding()]
param(
	[ValidateSet("Debug", "Release")]
	[string]$Configuration = "Release",

	[ValidateSet("minimal", "normal", "detailed", "diagnostic")]
	[string]$ConsoleVerbosity = "detailed",

	# Default runs both scenarios. Narrow it to one, e.g.
	#   -TestFilter "Chrome_TypePartialWord_ClickPrediction_InsertsCompletedWord"
	[string]$TestFilter = "Chrome_TypePartialWord_",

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

# Ensure Read&Write and Chrome are fully closed before the test launches them fresh.
# Chrome spawns many child processes; kill all of them and verify they actually exited.
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Closing stale Read&Write and Chrome processes" -ForegroundColor Cyan
Get-Process -Name "ReadAndWrite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "chrome"       -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 3
$remaining = @(Get-Process -Name "chrome" -ErrorAction SilentlyContinue)
if ($remaining.Count -gt 0) {
    Write-Warning "Retrying Chrome cleanup for $($remaining.Count) stubborn process(es)..."
    $remaining | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 3
}

$testProject = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$runSettings = Join-Path $PSScriptRoot "..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.runsettings"

$testProjectAbsolute = (Resolve-Path $testProject).Path
$runSettingsAbsolute = (Resolve-Path $runSettings).Path

Write-Host "Running Chrome Prediction tests..."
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
