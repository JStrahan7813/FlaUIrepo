# Set environment variables for test execution in pipeline
# This makes pipeline variables available as environment variables for .NET tests

Write-Host "Setting test environment variables..."

# Get pipeline variable (automatically available as environment variable)
$licensePath = $env:RW_E2E_LICENSE_FIXTURE_PATH

if ([string]::IsNullOrWhiteSpace($licensePath)) {
    Write-Error "RW_E2E_LICENSE_FIXTURE_PATH pipeline variable is not set"
    exit 1
}

# Set as environment variable for subsequent tasks
Write-Host "##vso[task.setvariable variable=RW_E2E_LICENSE_FIXTURE_PATH]$licensePath"
Write-Host "##vso[task.setvariable variable=RW_E2E_RW_PRODUCT_CODE]7QFZ9AUY"

# Display values for verification
Write-Host "License fixture path: $licensePath"
Write-Host "Product code: 7QFZ9AUY"
Write-Host "Environment variables configured for test execution"
