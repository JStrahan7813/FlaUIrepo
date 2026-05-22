# set this to your local license file path to run tests locally without pipeline variables
# $env:RW_E2E_LICENSE_FIXTURE_PATH = "$PSScriptRoot\..\tests\RW.Desktop.E2E\data\license-fixtures\Licence_Files\DQ43VUK9_WP_UK_Single_Perpetual_New.licence"

Write-Host "License path set to: $env:RW_E2E_LICENSE_FIXTURE_PATH"

if (Test-Path $env:RW_E2E_LICENSE_FIXTURE_PATH) {
    Write-Host "License file found" -ForegroundColor Green
} else {
    Write-Host "WARNING: License file not found at path" -ForegroundColor Yellow
}