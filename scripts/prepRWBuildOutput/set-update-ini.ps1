[CmdletBinding()]
param(
    [string]$RWBuildOutputRoot,
    [string]$Edition = "Workplace",
    [Parameter(Mandatory = $true)]
    [string]$Version
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

# An undefined ADO variable is not expanded: "$(WorkplaceVersion)" reaches the script literally.
if ([string]::IsNullOrWhiteSpace($Version) -or $Version -match '^\$\(.*\)$') {
    Write-Host "ERROR: Version is empty or an unresolved ADO macro ('$Version'). Define the WorkplaceVersion variable in Azure DevOps." -ForegroundColor Red
    exit 1
}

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

Write-Host "Updating $iniPath with Edition=$Edition, Version=$Version"

$lines = @(Get-Content -LiteralPath $iniPath)

function Set-IniValue {
    param([string[]]$Lines, [string]$Key, [string]$Value)

    $replaced = $false
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i] -match ('^\s*' + [regex]::Escape($Key) + '\s*=')) {
            $Lines[$i] = "$Key=$Value"
            $replaced = $true
        }
    }
    if (-not $replaced) {
        Write-Host "WARNING: '$Key' not found in Update.ini; appending it." -ForegroundColor Yellow
        $Lines += "$Key=$Value"
    }
    return ,$Lines
}

$lines = Set-IniValue -Lines $lines -Key "Edition" -Value $Edition
$lines = Set-IniValue -Lines $lines -Key "Version" -Value $Version

Set-Content -LiteralPath $iniPath -Value $lines

Write-Host "Update.ini now contains:"
Get-Content -LiteralPath $iniPath | ForEach-Object { Write-Host "  $_" }
