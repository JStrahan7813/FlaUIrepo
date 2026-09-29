# Run the Chrome + Read&Write Screenshot Reader test.
#
# Serves a deterministic localhost page with a passage, clicks Screenshot Reader on the Read&Write
# toolbar, drags a capture rectangle over the passage with real mouse input, and checks that
# Read&Write shows the recognised text back and reads it. The selection overlay and the recognised
# text are only visible as pixels, so the test makes two AI Eyes vision checks.
#
# THIS TEST MAKES AUDIBLE SOUND, and needs a voice plus an audio output device on the machine -
# neither is present on a stock cloud agent. Read&Write's result window is created by the first
# speech highlight event, so with no voice it never opens however well recognition went.
#
# It also needs a real interactive desktop: the selection overlay reads raw mouse messages, so the
# capture rectangle cannot be drawn through UI Automation.
#
# Knobs:
#   RW_E2E_SCREENSHOT_OCR_TIMEOUT_SEC  (default 90)  budget for recognition and the result window
#
# The feature must be enabled in the staged settings profile. Check before blaming a selector:
#   Select-Xml "$env:APPDATA\Texthelp\ReadAndWrite\12\RWSettings.xml" `
#       -XPath '//AppBar/FeatureItem[@FeatureName="Screenshot Reader"]' |
#       ForEach-Object { $_.Node.FeatureStatus }

[CmdletBinding()]
param(
	[ValidateSet("Debug", "Release")]
	[string]$Configuration = "Release",

	[ValidateSet("minimal", "normal", "detailed", "diagnostic")]
	[string]$ConsoleVerbosity = "detailed",

	[string]$TestFilter = "ChromeScreenshotReaderTests",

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

Write-Host "This test plays speech out loud and takes over the mouse." -ForegroundColor Yellow

# Both AI Eyes checks need an OpenAI API key - the capture rectangle and the recognised text are
# only visible as pixels. Without a key the test FAILS there; RW_E2E_REQUIRE_AI_KEY=false ignores it.
if ([string]::IsNullOrWhiteSpace($env:gptKey) -and [string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) {
	Write-Warning "AI vision check: neither gptKey nor OPENAI_API_KEY is set - the test will fail at the vision step."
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

Write-Host "Running Chrome Screenshot Reader test..."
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
