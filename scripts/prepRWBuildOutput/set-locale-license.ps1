[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$LocaleName = "UK",
    [string]$RWBuildOutputRoot,
    [string]$LicenseRoot,
    [string]$LicenseSource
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

if ([string]::IsNullOrWhiteSpace($LicenseRoot)) {
    $LicenseRoot = Join-Path $repoRoot "tests\RW.Desktop.E2E\data\license-fixtures\Licence_Files"
}

$localeRoot = Join-Path $RWBuildOutputRoot "Locale"
$destinationLocaleFolder = Join-Path $localeRoot $LocaleName
$destinationLocalAdminFolder = Join-Path $destinationLocaleFolder "LocalAdmin"

$resolvedLicense = $null
if (-not [string]::IsNullOrWhiteSpace($LicenseSource)) {
    if ([System.IO.Path]::IsPathRooted($LicenseSource)) {
        if (Test-Path -LiteralPath $LicenseSource -PathType Leaf) {
            $resolvedLicense = (Resolve-Path -LiteralPath $LicenseSource).Path
        }
        else {
            Write-Host "ERROR: License source file not found at $LicenseSource" -ForegroundColor Red
            exit 1
        }
    }
    else {
        $licenseCandidate = Join-Path $LicenseRoot $LicenseSource
        if (Test-Path -LiteralPath $licenseCandidate -PathType Leaf) {
            $resolvedLicense = (Resolve-Path -LiteralPath $licenseCandidate).Path
        }
        else {
            Write-Host "ERROR: License source file not found at $licenseCandidate" -ForegroundColor Red
            exit 1
        }
    }
}
else {
    if (-not (Test-Path -LiteralPath $LicenseRoot -PathType Container)) {
        Write-Host "ERROR: License folder not found at $LicenseRoot" -ForegroundColor Red
        exit 1
    }

    $licenseFiles = @(Get-ChildItem -LiteralPath $LicenseRoot -File -Filter *.licence | Sort-Object Name)
    if ($licenseFiles.Count -eq 0) {
        Write-Host "ERROR: No .licence files found in $LicenseRoot" -ForegroundColor Red
        exit 1
    }

    $preferredLicense = $licenseFiles | Where-Object { $_.Name -ieq "ReadAndWrite.licence" } | Select-Object -First 1
    if ($null -ne $preferredLicense) {
        $resolvedLicense = $preferredLicense.FullName
    }
    else {
        $resolvedLicense = $licenseFiles[0].FullName
    }
}

$licenseFileName = Split-Path -Path $resolvedLicense -Leaf
$destinationLicensePath = Join-Path $destinationLocalAdminFolder $licenseFileName

Write-Host "RWBuildOutput Locale : $localeRoot"
Write-Host "Requested locale     : $LocaleName"
Write-Host "License source       : $resolvedLicense"

if (-not (Test-Path -LiteralPath $destinationLocaleFolder -PathType Container)) {
    Write-Host "ERROR: Locale folder not found at $destinationLocaleFolder" -ForegroundColor Red
    exit 1
}

if ($PSCmdlet.ShouldProcess($destinationLocalAdminFolder, "Create LocalAdmin folder")) {
    New-Item -Path $destinationLocalAdminFolder -ItemType Directory -Force | Out-Null
}

if ($PSCmdlet.ShouldProcess($resolvedLicense, "Copy license to $destinationLicensePath")) {
    Copy-Item -LiteralPath $resolvedLicense -Destination $destinationLicensePath -Force
}

if ($WhatIfPreference) {
    Write-Host "WhatIf complete: would copy '$licenseFileName' to '$destinationLocalAdminFolder'." -ForegroundColor Yellow
}
else {
    Write-Host "License copied to    : $destinationLicensePath" -ForegroundColor Green
}
