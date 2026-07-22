# Extract Read&Write.exe from read&write.zip to installers folder

param(
    [string]$ZipFile = (Join-Path $PSScriptRoot "..\read&write.zip"),
    [string]$Destination = (Join-Path $PSScriptRoot "..\installers")
)

if (-not (Test-Path $ZipFile)) {
    Write-Host "ERROR: read&write.zip not found at $ZipFile" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path $Destination)) {
    New-Item -Path $Destination -ItemType Directory -Force | Out-Null
}

Write-Host "Extracting Read&Write.exe from $ZipFile to $Destination..."

Expand-Archive -Path $ZipFile -DestinationPath $Destination -Force

$extractedExe = Join-Path $Destination "read&write.exe"
$targetExe = Join-Path $Destination "Read&Write.exe"

if (-not (Test-Path $targetExe) -and (Test-Path $extractedExe)) {
    Move-Item -Path $extractedExe -Destination $targetExe -Force
}

if (-not (Test-Path $targetExe)) {
    Write-Host "ERROR: Read&Write.exe was not extracted to $Destination" -ForegroundColor Red
    exit 1
}

Write-Host "Extraction complete: $targetExe" -ForegroundColor Green