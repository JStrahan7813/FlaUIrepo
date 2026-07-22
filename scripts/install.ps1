# Install Read&Write from MSI installer in installers/setup folder
# Requires Administrator privileges

# Check if running as Administrator
$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host "ERROR: This script requires Administrator privileges." -ForegroundColor Red
    Write-Host "Right-click PowerShell and select 'Run as Administrator'" -ForegroundColor Yellow
    exit 1
}

Write-Host "Installing Read&Write..."

$setupDir = "$PSScriptRoot\..\installers\setup"
$logPath = "$PSScriptRoot\..\install_log.txt"

# Run from setup directory so MSI can find .cab files
Push-Location $setupDir
try {
    $arguments = "/i `"Setup.msi`" /qn /norestart ALLUSERS=1 /L*V `"$logPath`""
    $process = Start-Process "msiexec.exe" -ArgumentList $arguments -Wait -NoNewWindow -PassThru
} finally {
    Pop-Location
}

if ($process.ExitCode -eq 0) {
    Write-Host "Installation successful" -ForegroundColor Green
} else {
    Write-Host "Installation failed with exit code: $($process.ExitCode)" -ForegroundColor Red
    Write-Host "Check log: $logPath"
    exit 1
}
