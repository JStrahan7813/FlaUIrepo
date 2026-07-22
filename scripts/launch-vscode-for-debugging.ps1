# Launch VS Code with test environment variables set for debugging tests locally

$env:RW_E2E_LICENSE_FIXTURE_PATH = "$PSScriptRoot\..\tests\RW.Desktop.E2E\data\license-fixtures\Licence_Files\DQ43VUK9_WP_UK_Single_Perpetual_New.licence"
$env:RW_E2E_RW_PRODUCT_CODE = "7QFZ9AUY"
$env:RW_E2E_UI_TIMEOUT_SEC = "60"

Write-Host "Environment variables set:"
Write-Host "  RW_E2E_LICENSE_FIXTURE_PATH = $env:RW_E2E_LICENSE_FIXTURE_PATH"

Write-Host "Launching VS Code..."
code .
