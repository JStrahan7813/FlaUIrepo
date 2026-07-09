[CmdletBinding()]
param(
    [string]$LicenseFixturePath,
    [string]$ProductCode,
    [string]$SettingsFixturePath
)

# Priority order:
# 1) Explicit script parameter
# 2) Existing RW_E2E_LICENSE_FIXTURE_PATH from caller/pipeline
# 3) Local default fixture path for developer runs
$defaultLicensePath = "$PSScriptRoot\..\tests\RW.Desktop.E2E\data\license-fixtures\Licence_Files\DQ43VUK9_WP_UK_Single_Perpetual_New.licence"
$defaultProductCode = "7QFZ9AUY"
$defaultSettingsPath = "$PSScriptRoot\..\tests\RW.Desktop.E2E\data\license-fixtures\Settings_Files\UK_Workplace_RWSettings.xml"
$defaultRwExecutablePath = "$PSScriptRoot\..\installers\RWBuildOutput\ReadAndWrite.exe"

if (-not [string]::IsNullOrWhiteSpace($LicenseFixturePath)) {
    $env:RW_E2E_LICENSE_FIXTURE_PATH = $LicenseFixturePath
} elseif ([string]::IsNullOrWhiteSpace($env:RW_E2E_LICENSE_FIXTURE_PATH)) {
    $env:RW_E2E_LICENSE_FIXTURE_PATH = $defaultLicensePath
}

# Set RW_E2E_RW_LICENSE_FILE to the same path for bootstrap (used by RwLicenseBootstrap)
if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_LICENSE_FILE)) {
    $env:RW_E2E_RW_LICENSE_FILE = $env:RW_E2E_LICENSE_FIXTURE_PATH
}

if (-not [string]::IsNullOrWhiteSpace($ProductCode)) {
    $env:RW_E2E_RW_PRODUCT_CODE = $ProductCode
} elseif ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_PRODUCT_CODE)) {
    $env:RW_E2E_RW_PRODUCT_CODE = $defaultProductCode
}

if (-not [string]::IsNullOrWhiteSpace($SettingsFixturePath)) {
    $env:RW_E2E_SETTINGS_FIXTURE_PATH = $SettingsFixturePath
} elseif ([string]::IsNullOrWhiteSpace($env:RW_E2E_SETTINGS_FIXTURE_PATH)) {
    $env:RW_E2E_SETTINGS_FIXTURE_PATH = $defaultSettingsPath
}

if ([string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE) -and (Test-Path $defaultRwExecutablePath)) {
    $env:RW_E2E_RW_EXECUTABLE = (Resolve-Path $defaultRwExecutablePath).Path
}

Write-Host "License path set to: $env:RW_E2E_LICENSE_FIXTURE_PATH"
Write-Host "License bootstrap file set to: $env:RW_E2E_RW_LICENSE_FILE"
Write-Host "Product code set to: $env:RW_E2E_RW_PRODUCT_CODE"
Write-Host "Settings fixture path set to: $env:RW_E2E_SETTINGS_FIXTURE_PATH"
if (-not [string]::IsNullOrWhiteSpace($env:RW_E2E_RW_EXECUTABLE)) {
    Write-Host "Read&Write executable set to: $env:RW_E2E_RW_EXECUTABLE"
}

if (Test-Path $env:RW_E2E_LICENSE_FIXTURE_PATH) {
    Write-Host "License file found" -ForegroundColor Green
} else {
    Write-Host "WARNING: License file not found at path" -ForegroundColor Yellow
}

if (Test-Path $env:RW_E2E_RW_LICENSE_FILE) {
    Write-Host "License bootstrap file found" -ForegroundColor Green
} else {
    Write-Host "WARNING: License bootstrap file not found at path" -ForegroundColor Yellow
}

if (Test-Path $env:RW_E2E_SETTINGS_FIXTURE_PATH) {
    Write-Host "Settings fixture file found" -ForegroundColor Green
} else {
    Write-Host "WARNING: Settings fixture file not found at path" -ForegroundColor Yellow
}