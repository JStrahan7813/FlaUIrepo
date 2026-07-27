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

$sourceLocalAdmin = Join-Path $RWBuildOutputRoot "Locale\$LocaleName\LocalAdmin"
$targetDir = Join-Path $AppDataRoot "Texthelp\ReadAndWrite\12"

Write-Host "Source LocalAdmin : $sourceLocalAdmin"
Write-Host "Target directory  : $targetDir"

if (-not (Test-Path -LiteralPath $sourceLocalAdmin -PathType Container)) {
    Write-Host "ERROR: LocalAdmin folder not found at $sourceLocalAdmin" -ForegroundColor Red
    exit 1
}

if ($PSCmdlet.ShouldProcess($targetDir, "Create target directory")) {
    New-Item -Path $targetDir -ItemType Directory -Force | Out-Null
}

$sourceItems = @(Get-ChildItem -LiteralPath $sourceLocalAdmin -Force)
if ($sourceItems.Count -eq 0) {
    Write-Host "Source LocalAdmin is empty. Nothing to copy." -ForegroundColor Yellow
    return
}

$copiedCount = 0
foreach ($item in $sourceItems) {
    if ($PSCmdlet.ShouldProcess($item.FullName, "Copy to $targetDir")) {
        Copy-Item -LiteralPath $item.FullName -Destination $targetDir -Recurse -Force
        $copiedCount++
    }
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy $($sourceItems.Count) item(s) from '$sourceLocalAdmin' to '$targetDir'." -ForegroundColor Yellow
}
else {
    Write-Host "Copied $copiedCount item(s) from '$sourceLocalAdmin' to '$targetDir'." -ForegroundColor Green
}
