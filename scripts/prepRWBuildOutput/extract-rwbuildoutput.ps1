# Extract RWBuildOutput.zip to installers/RWBuildOutput

[CmdletBinding()]
param(
    [string]$ZipFile,
    [string]$Destination
)

# In CI (especially Azure DevOps inline PowerShell), $PSScriptRoot may point to _work\_temp.
# Prefer repository root from well-known env vars when available.
$repoRoot = if (-not [string]::IsNullOrWhiteSpace($env:BUILD_SOURCESDIRECTORY)) {
    $env:BUILD_SOURCESDIRECTORY
} elseif (-not [string]::IsNullOrWhiteSpace($env:SYSTEM_DEFAULTWORKINGDIRECTORY)) {
    $env:SYSTEM_DEFAULTWORKINGDIRECTORY
} else {
    (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
}

if ([string]::IsNullOrWhiteSpace($ZipFile)) {
    $ZipFile = Join-Path $repoRoot "RWBuildOutput.zip"
}

if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $repoRoot "installers\RWBuildOutput"
}

if (-not (Test-Path $ZipFile)) {
    Write-Host "ERROR: RWBuildOutput.zip not found at $ZipFile" -ForegroundColor Red
    exit 1
}

if (Test-Path $Destination) {
    Write-Host "Cleaning destination: $Destination"
    try {
        Remove-Item -Path $Destination -Recurse -Force -ErrorAction Stop
    } catch {
        Write-Host "ERROR: Failed to clean destination '$Destination'. $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
}

New-Item -Path $Destination -ItemType Directory -Force | Out-Null

Write-Host "Extracting RWBuildOutput.zip to $Destination..."

function Invoke-ExtractZip {
    param(
        [Parameter(Mandatory = $true)][string]$SourceZip,
        [Parameter(Mandatory = $true)][string]$TargetDirectory
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($SourceZip, $TargetDirectory)
}

function Test-LongPathExtractionError {
    param([System.Exception]$Exception)

    if ($null -eq $Exception) {
        return $false
    }

    $message = $Exception.ToString()
    return $message -match "Could not find a part of the path"
}

function Get-AvailableDriveLetter {
    foreach ($letter in @('X', 'Y', 'Z', 'W', 'V')) {
        if (-not (Test-Path ("$letter`:"))) {
            return $letter
        }
    }

    throw "No free drive letters available for temporary path shortening (tried X, Y, Z, W, V)."
}

try {
    Invoke-ExtractZip -SourceZip $ZipFile -TargetDirectory $Destination
} catch {
    $initialException = $_.Exception

    if (-not (Test-LongPathExtractionError -Exception $initialException)) {
        Write-Host "ERROR: Failed to extract '$ZipFile' to '$Destination'. $($initialException.Message)" -ForegroundColor Red
        exit 1
    }

    Write-Host "Detected potential Windows path-length issue; retrying extraction using temporary mapped drives..." -ForegroundColor Yellow

    $zipRoot = Split-Path -Path $ZipFile -Parent
    $zipLeaf = Split-Path -Path $ZipFile -Leaf
    $zipDrive = $null
    $destRoot = Split-Path -Path $Destination -Parent
    $destLeaf = Split-Path -Path $Destination -Leaf
    $destDrive = $null

    try {
        $zipDrive = Get-AvailableDriveLetter
        $zipDriveRoot = "$zipDrive`:"
        & subst $zipDriveRoot $zipRoot | Out-Null
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path ("$zipDrive`:\"))) {
            throw "Failed to create temporary drive mapping for zip root: $zipRoot"
        }

        $destDrive = Get-AvailableDriveLetter
        $destDriveRoot = "$destDrive`:"
        & subst $destDriveRoot $destRoot | Out-Null
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path ("$destDrive`:\"))) {
            throw "Failed to create temporary drive mapping for destination root: $destRoot"
        }

        $shortZip = "$zipDrive`:\$zipLeaf"
        $shortDestination = "$destDrive`:\$destLeaf"

        if (Test-Path $shortDestination) {
            Remove-Item -Path $shortDestination -Recurse -Force -ErrorAction Stop
        }
        New-Item -Path $shortDestination -ItemType Directory -Force | Out-Null

        Invoke-ExtractZip -SourceZip $shortZip -TargetDirectory $shortDestination
    } catch {
        Write-Host "ERROR: Failed to extract '$ZipFile' to '$Destination' after long-path retry. $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "Hint: enable Windows long paths on the build machine (LongPathsEnabled=1) if this persists." -ForegroundColor Yellow
        exit 1
    } finally {
        if (-not [string]::IsNullOrWhiteSpace($destDrive)) {
            & subst "$destDrive`:" /d | Out-Null
        }
        if (-not [string]::IsNullOrWhiteSpace($zipDrive)) {
            & subst "$zipDrive`:" /d | Out-Null
        }
    }
}

if (-not (Get-ChildItem -Path $Destination -Force | Select-Object -First 1)) {
    Write-Host "ERROR: RWBuildOutput.zip did not extract any files to $Destination" -ForegroundColor Red
    exit 1
}

Write-Host "Extraction complete: $Destination" -ForegroundColor Green