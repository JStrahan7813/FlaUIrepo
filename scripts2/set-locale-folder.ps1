[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$LocaleName = "UK",
    [string]$RWBuildOutputRoot,
    [string]$LocaleTempRoot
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

if ([string]::IsNullOrWhiteSpace($LocaleTempRoot)) {
    $LocaleTempRoot = Join-Path $repoRoot "Locale-temp"
}

$localeRoot = Join-Path $RWBuildOutputRoot "Locale"
$sourceLocaleFolder = Join-Path $LocaleTempRoot $LocaleName
$destinationLocaleFolder = Join-Path $localeRoot $LocaleName

Write-Host "RWBuildOutput Locale : $localeRoot"
Write-Host "Locale-temp root     : $LocaleTempRoot"
Write-Host "Requested locale     : $LocaleName"

if (-not (Test-Path -LiteralPath $localeRoot -PathType Container)) {
    Write-Host "ERROR: Locale folder not found at $localeRoot" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $LocaleTempRoot -PathType Container)) {
    Write-Host "ERROR: Locale-temp folder not found at $LocaleTempRoot" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $sourceLocaleFolder -PathType Container)) {
    $available = @(Get-ChildItem -LiteralPath $LocaleTempRoot -Directory -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name)
    Write-Host "ERROR: Requested locale '$LocaleName' not found in $LocaleTempRoot" -ForegroundColor Red
    if ($available.Count -gt 0) {
        Write-Host "Available locales: $($available -join ', ')" -ForegroundColor Yellow
    }
    exit 1
}

# Stage 1: remove all locale subfolders from RWBuildOutput/Locale.
$existingLocaleFolders = @(Get-ChildItem -LiteralPath $localeRoot -Directory -Force)
foreach ($folder in $existingLocaleFolders) {
    if ($PSCmdlet.ShouldProcess($folder.FullName, "Remove locale folder")) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}

# Stage 2: copy selected locale folder from Locale-temp back into RWBuildOutput/Locale.
if ($PSCmdlet.ShouldProcess($sourceLocaleFolder, "Copy selected locale to $destinationLocaleFolder")) {
    Copy-Item -LiteralPath $sourceLocaleFolder -Destination $destinationLocaleFolder -Recurse -Force
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would replace Locale contents with '$LocaleName' only." -ForegroundColor Yellow
}
else {
    Write-Host "Locale switched successfully. Active locale folder: $destinationLocaleFolder" -ForegroundColor Green
}
