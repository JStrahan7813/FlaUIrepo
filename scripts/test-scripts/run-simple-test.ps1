# Run a simple Read&Write smoke test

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

function Assert-InteractiveDesktop {
    $sessionId = (Get-Process -Id $PID).SessionId
    $isInteractive = [Environment]::UserInteractive -and $sessionId -ne 0

    if (-not $isInteractive) {
        throw @"
This test requires an interactive Windows desktop session (FlaUI/UIA).
Current session is non-interactive (SessionId=$sessionId, UserInteractive=$([Environment]::UserInteractive)).
Run the agent in interactive mode (autologon user) instead of a service account session.
"@
    }
}

$dotnetExe = Resolve-DotnetExecutable
Assert-InteractiveDesktop

# Initialize RW test environment in-process so env vars persist.
$licenseBootstrapScript = (Resolve-Path (Join-Path $PSScriptRoot "..\licenceLocalRepo.ps1")).Path
& $licenseBootstrapScript
$bootstrapExitCode = if (Get-Variable -Name LASTEXITCODE -ErrorAction SilentlyContinue) {
    $LASTEXITCODE
} else {
    0
}
if ($bootstrapExitCode -ne 0) {
    throw "license/bootstrap environment setup failed with exit code $bootstrapExitCode"
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is still unset after environment bootstrap. Tests may skip if default install path is unavailable."
} else {
    Write-Host "RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

$testProject = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$testFilter = "ReadWriteBasicTests.ReadAndWrite_MainWindow_IsAvailable"

Write-Host "Running simple toolbar availability test..."
Write-Host "Using dotnet: $dotnetExe"

Write-Host ""
Write-Host "Building test project (Release)..."
& $dotnetExe build $testProject -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed" -ForegroundColor Red
    exit 1
}

Write-Host ""
$output = & $dotnetExe test $testProject -c Release --filter "FullyQualifiedName~$testFilter" --logger "console;verbosity=normal" --no-build 2>&1
$output | ForEach-Object { Write-Host $_ }
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    Write-Host "Test failed" -ForegroundColor Red
    exit 1
}

# dotnet test exits 0 even when tests are skipped; treat skipped as failure
if ($output -match "Skipped:\s+[1-9]") {
    Write-Host "Test failed - one or more tests were skipped" -ForegroundColor Red
    exit 1
}

Write-Host "Test passed" -ForegroundColor Green
