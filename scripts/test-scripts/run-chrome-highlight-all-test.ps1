# Run the Chrome + Read&Write Highlight All Content test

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

# Use the repo RWBuildOutput exe unless the caller has already set RW_E2E_RW_EXECUTABLE.
if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    $defaultRwExePath = Join-Path $PSScriptRoot "..\..\installers\RWBuildOutput\ReadAndWrite.exe"
    if (Test-Path $defaultRwExePath) {
        $env:RW_E2E_RW_EXECUTABLE = $defaultRwExePath
    }
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is not set and ReadAndWrite.exe was not found in installers\RWBuildOutput."
} else {
    Write-Host "RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

# AI vision check requires an OpenAI API key (gptKey or OPENAI_API_KEY).
# On a pipeline agent, map the secret variable in your task's env: block so it reaches this process.
# If neither is set the vision assertion will be skipped (Assert.Ignore) rather than failed.
if (-not [string]::IsNullOrWhiteSpace($env:gptKey)) {
    Write-Host "AI vision check: gptKey is set — vision assertion will run." -ForegroundColor DarkGray
} elseif (-not [string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) {
    Write-Host "AI vision check: OPENAI_API_KEY is set — vision assertion will run." -ForegroundColor DarkGray
} else {
    Write-Warning "AI vision check: neither gptKey nor OPENAI_API_KEY is set. The vision assertion will be skipped (Assert.Ignore). Set one of these env vars to get a real pass/fail."
}

# Ensure Read&Write and Chrome are fully closed before the test launches them fresh.
# Chrome spawns many child processes; kill all of them.
Get-Process -Name "ReadAndWrite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "chrome"       -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 3

# Verify cleanup — Chrome child processes can be slow to exit.
$remaining = @(Get-Process -Name "chrome" -ErrorAction SilentlyContinue)
if ($remaining.Count -gt 0) {
    Write-Warning "Retrying Chrome cleanup for $($remaining.Count) stubborn process(es)..."
    $remaining | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 3
}

$testProject  = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$runSettings  = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.runsettings"
$testFilter   = "Chrome_SelectAllContent_Highlight_AppearsYellow"

$testProjectAbsolute = (Resolve-Path $testProject).Path
$runSettingsAbsolute = (Resolve-Path $runSettings).Path

Write-Host "Running Chrome + Read&Write Highlight All Content test..."
Write-Host "Using dotnet  : $dotnetExe"
Write-Host "Test project  : $testProjectAbsolute"
Write-Host "Run settings  : $runSettingsAbsolute"
Write-Host "Filter        : $testFilter"

Write-Host ""
Write-Host "============ Building Test Project ============" -ForegroundColor Cyan
& $dotnetExe build $testProjectAbsolute -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed" -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "============ Running Test ============" -ForegroundColor Cyan
& $dotnetExe test $testProjectAbsolute -c Release --settings $runSettingsAbsolute --filter "FullyQualifiedName~$testFilter" --logger "console;verbosity=detailed" --no-build
$exitCode = $LASTEXITCODE
Write-Host "============ End Test ============" -ForegroundColor Cyan
Write-Host ""

if ($exitCode -ne 0) {
    Write-Host "Test failed with exit code $exitCode" -ForegroundColor Red
    exit $exitCode
}

Write-Host "Test passed." -ForegroundColor Green
