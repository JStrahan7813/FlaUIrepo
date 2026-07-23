# Run the Word + Read&Write Dictionary test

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

# Initialize RW test environment in-process so env vars persist.
$licenseBootstrapScript = (Resolve-Path (Join-Path $PSScriptRoot "..\licenceLocalRepo.ps1")).Path
& $licenseBootstrapScript
$bootstrapExitCode = if (Get-Variable -Name LASTEXITCODE -ErrorAction SilentlyContinue) { $LASTEXITCODE } else { 0 }
if ($bootstrapExitCode -ne 0) {
    throw "License/bootstrap environment setup failed with exit code $bootstrapExitCode"
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Warning "RW_E2E_RW_EXECUTABLE is still unset after environment bootstrap. Tests may skip if default install path is unavailable."
} else {
    Write-Host "RW executable: $env:RW_E2E_RW_EXECUTABLE" -ForegroundColor DarkGray
}

# Ensure Read&Write and Word are fully closed before the test launches them fresh.
Get-Process -Name "ReadAndWrite" -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name "WINWORD"      -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 2

$testProject  = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$runSettings  = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.runsettings"
$testFilter   = "Word_SelectWord_DictionaryToolbar_OpensDictionaryDialog"

$testProjectAbsolute = (Resolve-Path $testProject).Path
$runSettingsAbsolute = (Resolve-Path $runSettings).Path

Write-Host "Running Word Dictionary test..."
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
    Write-Host "Test failed" -ForegroundColor Red
    exit 1
}

Write-Host "Test passed" -ForegroundColor Green
exit 0
