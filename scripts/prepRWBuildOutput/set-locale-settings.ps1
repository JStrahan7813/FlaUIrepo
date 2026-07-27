[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$LocaleName = "UK",
    [string]$RWBuildOutputRoot,
    [string]$SettingsRoot,
    [string]$SettingsSource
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

if ([string]::IsNullOrWhiteSpace($SettingsRoot)) {
    $SettingsRoot = Join-Path $repoRoot "tests\RW.Desktop.E2E\data\license-fixtures\Settings_Files"
}

$localeRoot = Join-Path $RWBuildOutputRoot "Locale"
$destinationLocaleFolder = Join-Path $localeRoot $LocaleName
$destinationLocalAdminFolder = Join-Path $destinationLocaleFolder "LocalAdmin"

$resolvedSettings = $null
if (-not [string]::IsNullOrWhiteSpace($SettingsSource)) {
    if ([System.IO.Path]::IsPathRooted($SettingsSource)) {
        if (Test-Path -LiteralPath $SettingsSource -PathType Leaf) {
            $resolvedSettings = (Resolve-Path -LiteralPath $SettingsSource).Path
        }
        else {
            Write-Host "ERROR: Settings source file not found at $SettingsSource" -ForegroundColor Red
            exit 1
        }
    }
    else {
        $settingsCandidate = Join-Path $SettingsRoot $SettingsSource
        if (Test-Path -LiteralPath $settingsCandidate -PathType Leaf) {
            $resolvedSettings = (Resolve-Path -LiteralPath $settingsCandidate).Path
        }
        else {
            Write-Host "ERROR: Settings source file not found at $settingsCandidate" -ForegroundColor Red
            exit 1
        }
    }
}
else {
    if (-not (Test-Path -LiteralPath $SettingsRoot -PathType Container)) {
        Write-Host "ERROR: Settings folder not found at $SettingsRoot" -ForegroundColor Red
        exit 1
    }

    $defaultSettingsPath = Join-Path $SettingsRoot "RWSettings.xml"
    if (Test-Path -LiteralPath $defaultSettingsPath -PathType Leaf) {
        $resolvedSettings = (Resolve-Path -LiteralPath $defaultSettingsPath).Path
    }
    else {
        $settingsFiles = @(Get-ChildItem -LiteralPath $SettingsRoot -File -Filter *.xml | Sort-Object Name)
        if ($settingsFiles.Count -eq 0) {
            Write-Host "ERROR: No .xml settings files found in $SettingsRoot" -ForegroundColor Red
            exit 1
        }

        $resolvedSettings = $settingsFiles[0].FullName
    }
}

$settingsFileName = Split-Path -Path $resolvedSettings -Leaf
$destinationSettingsPath = Join-Path $destinationLocalAdminFolder $settingsFileName

Write-Host "RWBuildOutput Locale : $localeRoot"
Write-Host "Requested locale     : $LocaleName"
Write-Host "Settings source      : $resolvedSettings"

if (-not (Test-Path -LiteralPath $destinationLocaleFolder -PathType Container)) {
    Write-Host "ERROR: Locale folder not found at $destinationLocaleFolder" -ForegroundColor Red
    exit 1
}

if ($PSCmdlet.ShouldProcess($destinationLocalAdminFolder, "Create LocalAdmin folder")) {
    New-Item -Path $destinationLocalAdminFolder -ItemType Directory -Force | Out-Null
}

if ($PSCmdlet.ShouldProcess($resolvedSettings, "Copy settings to $destinationSettingsPath")) {
    Copy-Item -LiteralPath $resolvedSettings -Destination $destinationSettingsPath -Force
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy '$settingsFileName' to '$destinationLocalAdminFolder'." -ForegroundColor Yellow
}
else {
    Write-Host "Settings copied to   : $destinationSettingsPath" -ForegroundColor Green
}
