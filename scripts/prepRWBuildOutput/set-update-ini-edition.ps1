[CmdletBinding()]
param(
    [string]$RWBuildOutputRoot,
    [string]$Edition = "Workplace"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$repoRoot = if (-not [string]::IsNullOrWhiteSpace($env:BUILD_SOURCESDIRECTORY)) {
    $env:BUILD_SOURCESDIRECTORY
} elseif (-not [string]::IsNullOrWhiteSpace($env:SYSTEM_DEFAULTWORKINGDIRECTORY)) {
    $env:SYSTEM_DEFAULTWORKINGDIRECTORY
} else {
    (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

if ([string]::IsNullOrWhiteSpace($RWBuildOutputRoot)) {
    $RWBuildOutputRoot = Join-Path $repoRoot "installers\RWBuildOutput"
}

if (-not (Test-Path -LiteralPath $RWBuildOutputRoot -PathType Container)) {
    Write-Host "ERROR: RWBuildOutput folder not found at $RWBuildOutputRoot" -ForegroundColor Red
    exit 1
}

# Prefer Update.ini at the root of the drop; otherwise search below it.
$iniPath = Join-Path $RWBuildOutputRoot "Update.ini"
if (-not (Test-Path -LiteralPath $iniPath -PathType Leaf)) {
    $found = @(Get-ChildItem -LiteralPath $RWBuildOutputRoot -Filter "Update.ini" -Recurse -File -ErrorAction SilentlyContinue)
    if ($found.Count -eq 0) {
        Write-Host "ERROR: Update.ini not found under $RWBuildOutputRoot" -ForegroundColor Red
        exit 1
    }
    $iniPath = $found[0].FullName
}

Write-Host "Updating $iniPath with Edition=$Edition"

$lines = @(Get-Content -LiteralPath $iniPath)
$newLine = "Edition=$Edition"
$replaced = $false

for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^\s*Edition\s*=') {
        $lines[$i] = $newLine
        $replaced = $true
    }
}

if (-not $replaced) {
    $lines += $newLine
}

Set-Content -LiteralPath $iniPath -Value $lines

Write-Host "Update.ini now contains:"
Get-Content -LiteralPath $iniPath | ForEach-Object { Write-Host "  $_" }
