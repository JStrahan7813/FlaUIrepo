# Extract setup.zip to installers/setup folder

$zipFile = "$PSScriptRoot\..\setup.zip"
$destination = "$PSScriptRoot\..\installers\setup"

if (-not (Test-Path $zipFile)) {
    Write-Host "ERROR: setup.zip not found in root directory" -ForegroundColor Red
    exit 1
}

Write-Host "Extracting setup.zip to $destination..."

# Create destination directory if it doesn't exist
if (-not (Test-Path $destination)) {
    New-Item -Path $destination -ItemType Directory -Force | Out-Null
}

# Extract the zip file
Expand-Archive -Path $zipFile -DestinationPath $destination -Force

Write-Host "Extraction complete" -ForegroundColor Green
