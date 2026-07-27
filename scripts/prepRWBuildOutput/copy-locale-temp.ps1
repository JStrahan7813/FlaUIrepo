[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$RWBuildOutputRoot,
    [string]$Destination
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

if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $repoRoot "Locale-temp"
}

$sourceLocale = Join-Path $RWBuildOutputRoot "Locale"

Write-Host "Source Locale      : $sourceLocale"
Write-Host "Destination folder : $Destination"

if (-not (Test-Path -LiteralPath $sourceLocale -PathType Container)) {
    Write-Host "ERROR: Locale folder not found at $sourceLocale" -ForegroundColor Red
    exit 1
}

if (Test-Path -LiteralPath $Destination) {
    if ($PSCmdlet.ShouldProcess($Destination, "Remove existing destination folder")) {
        Remove-Item -LiteralPath $Destination -Recurse -Force
    }
}

if ($PSCmdlet.ShouldProcess($Destination, "Create destination folder")) {
    New-Item -Path $Destination -ItemType Directory -Force | Out-Null
}

$sourceItems = @(Get-ChildItem -LiteralPath $sourceLocale -Force)
$copiedCount = 0

foreach ($item in $sourceItems) {
    if ($PSCmdlet.ShouldProcess($item.FullName, "Copy to $Destination")) {
        Copy-Item -LiteralPath $item.FullName -Destination $Destination -Recurse -Force
        $copiedCount++
    }
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy $($sourceItems.Count) item(s) from '$sourceLocale' to '$Destination'" -ForegroundColor Yellow
}
else {
    Write-Host "Copied $copiedCount item(s) from '$sourceLocale' to '$Destination'" -ForegroundColor Green
}
