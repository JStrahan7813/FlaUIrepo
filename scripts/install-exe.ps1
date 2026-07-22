# Install Read&Write from EXE installer in installers/setup folder
# Requires Administrator privileges

param(
    [string]$InstallerPath = (Join-Path $PSScriptRoot "..\installers\read&write.exe"),
    [string]$LogPath = (Join-Path $PSScriptRoot "..\install_exe_log.txt"),
    [string]$MsiArguments = '/qn /norestart ALLUSERS=1'
)

# Check if running as Administrator
$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host "ERROR: This script requires Administrator privileges." -ForegroundColor Red
    Write-Host "Right-click PowerShell and select 'Run as Administrator'" -ForegroundColor Yellow
    exit 1
}

if (-not (Test-Path $InstallerPath)) {
    Write-Host "ERROR: EXE installer not found at $InstallerPath" -ForegroundColor Red
    exit 1
}

Write-Host "Installing Read&Write from EXE bootstrap..."
Write-Host "Installer: $InstallerPath"
Write-Host "Log: $LogPath"

$argumentList = @(
    '/s'
    "/v`"$MsiArguments /L*V `"$LogPath`"`""
)

try {
    $process = Start-Process -FilePath $InstallerPath -ArgumentList $argumentList -Wait -NoNewWindow -PassThru
} catch {
    Write-Host "Installation failed to start: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

if ($process.ExitCode -eq 0) {
    Write-Host "Installation successful" -ForegroundColor Green
} else {
    Write-Host "Installation failed with exit code: $($process.ExitCode)" -ForegroundColor Red
    Write-Host "Check log: $LogPath"
    exit 1
}