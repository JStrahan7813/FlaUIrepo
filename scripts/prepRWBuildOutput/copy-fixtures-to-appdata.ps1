[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$LicenceFixturesRoot,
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
    (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

if ([string]::IsNullOrWhiteSpace($LicenceFixturesRoot)) {
    $LicenceFixturesRoot = Join-Path $repoRoot "tests\RW.Desktop.E2E\data\license-fixtures"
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

$sourceLicence  = Join-Path $LicenceFixturesRoot "Licence_Files\ReadAndWrite.licence"
$sourceSettings = Join-Path $LicenceFixturesRoot "Settings_Files\UK_Workplace_RWSettings.xml"
$targetDir      = Join-Path $AppDataRoot "Texthelp\ReadAndWrite\12"
$targetLicence  = Join-Path $targetDir "ReadAndWrite.licence"
$targetSettings = Join-Path $targetDir "RWSettings.xml"

Write-Host "Source licence   : $sourceLicence"
Write-Host "Target licence   : $targetLicence"
Write-Host "Source settings  : $sourceSettings"
Write-Host "Target settings  : $targetSettings"

if (-not (Test-Path -LiteralPath $sourceLicence -PathType Leaf)) {
    Write-Host "ERROR: Source licence not found at $sourceLicence" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $sourceSettings -PathType Leaf)) {
    Write-Host "ERROR: Source settings file not found at $sourceSettings" -ForegroundColor Red
    exit 1
}

if ($PSCmdlet.ShouldProcess($targetDir, "Create target directory")) {
    New-Item -Path $targetDir -ItemType Directory -Force | Out-Null
}

if ($PSCmdlet.ShouldProcess($sourceLicence, "Copy to $targetLicence")) {
    Copy-Item -LiteralPath $sourceLicence -Destination $targetLicence -Force
}

if ($PSCmdlet.ShouldProcess($sourceSettings, "Copy to $targetSettings")) {
    Copy-Item -LiteralPath $sourceSettings -Destination $targetSettings -Force
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy ReadAndWrite.licence and UK_Workplace_RWSettings.xml to '$targetDir'." -ForegroundColor Yellow
}
else {
    Write-Host "Copied ReadAndWrite.licence to '$targetLicence'." -ForegroundColor Green
    Write-Host "Copied UK_Workplace_RWSettings.xml as RWSettings.xml to '$targetSettings'." -ForegroundColor Green
}
