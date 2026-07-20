[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$LocaleName = "UK",
    [string]$RWBuildOutputRoot,
    [string]$AppDataRoot,
    [string]$UserName
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

# In CI (especially Azure DevOps inline PowerShell), $PSScriptRoot may point to _work\_temp.
# Prefer repository root from well-known env vars when available.
$repoRoot = if (-not [string]::IsNullOrWhiteSpace($env:BUILD_SOURCESDIRECTORY)) {
    $env:BUILD_SOURCESDIRECTORY
} elseif (-not [string]::IsNullOrWhiteSpace($env:SYSTEM_DEFAULTWORKINGDIRECTORY)) {
    $env:SYSTEM_DEFAULTWORKINGDIRECTORY
} else {
    (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
}

if ([string]::IsNullOrWhiteSpace($RWBuildOutputRoot)) {
    $RWBuildOutputRoot = Join-Path $repoRoot "installers\RWBuildOutput"
}

if ([string]::IsNullOrWhiteSpace($AppDataRoot) -and -not [string]::IsNullOrWhiteSpace($UserName)) {
    $AppDataRoot = Join-Path "C:\Users" "$UserName\AppData\Roaming"
}

if ([string]::IsNullOrWhiteSpace($AppDataRoot)) {
    $AppDataRoot = [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)
}

if ([string]::IsNullOrWhiteSpace($AppDataRoot)) {
    throw "Could not resolve AppData root path."
}

$sourceLicense = Join-Path $RWBuildOutputRoot "Locale\$LocaleName\LocalAdmin\ReadAndWrite.licence"
$sourceSettings = Join-Path $RWBuildOutputRoot "Locale\$LocaleName\LocalAdmin\RWSettings.xml"
$targetDir = Join-Path $AppDataRoot "Texthelp\ReadAndWrite\12"
$targetLicense = Join-Path $targetDir "ReadAndWrite.licence"
$targetSettings = Join-Path $targetDir "RWSettings.xml"

Write-Host "Source license   : $sourceLicense"
Write-Host "Target license   : $targetLicense"
Write-Host "Source settings  : $sourceSettings"
Write-Host "Target settings  : $targetSettings"

if (-not (Test-Path -LiteralPath $sourceLicense -PathType Leaf)) {
    Write-Host "ERROR: Source license not found at $sourceLicense" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $sourceSettings -PathType Leaf)) {
    Write-Host "ERROR: Source settings file not found at $sourceSettings" -ForegroundColor Red
    exit 1
}

if ($PSCmdlet.ShouldProcess($targetDir, "Create target directory")) {
    New-Item -Path $targetDir -ItemType Directory -Force | Out-Null
}

if ($PSCmdlet.ShouldProcess($sourceLicense, "Copy to $targetLicense")) {
    Copy-Item -LiteralPath $sourceLicense -Destination $targetLicense -Force
}

if ($PSCmdlet.ShouldProcess($sourceSettings, "Copy to $targetSettings")) {
    Copy-Item -LiteralPath $sourceSettings -Destination $targetSettings -Force
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy ReadAndWrite.licence and RWSettings.xml to '$targetDir'." -ForegroundColor Yellow
}
else {
    Write-Host "Copied ReadAndWrite.licence to '$targetLicense'." -ForegroundColor Green
    Write-Host "Copied RWSettings.xml to '$targetSettings'." -ForegroundColor Green
}