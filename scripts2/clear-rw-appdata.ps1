[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$AppDataRoot,
    [string]$UserName
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

if ([string]::IsNullOrWhiteSpace($AppDataRoot) -and -not [string]::IsNullOrWhiteSpace($UserName)) {
    $AppDataRoot = Join-Path "C:\Users" "$UserName\AppData\Roaming"
}

if ([string]::IsNullOrWhiteSpace($AppDataRoot)) {
    # Default to the profile running this script; no username hardcoding required.
    $AppDataRoot = [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)
}

if ([string]::IsNullOrWhiteSpace($AppDataRoot)) {
    throw "Could not resolve AppData root path."
}

$targetDir = Join-Path $AppDataRoot "Texthelp\ReadAndWrite\12"
Write-Host "Target directory: $targetDir"

if (-not (Test-Path -LiteralPath $targetDir -PathType Container)) {
    Write-Host "Directory does not exist. Nothing to clear."
    return
}

$items = @(Get-ChildItem -LiteralPath $targetDir -Force)
if ($items.Count -eq 0) {
    Write-Host "Directory is already empty."
    return
}

foreach ($item in $items) {
    if ($PSCmdlet.ShouldProcess($item.FullName, "Remove")) {
        if ($item.PSIsContainer) {
            Remove-Item -LiteralPath $item.FullName -Recurse -Force
        }
        else {
            Remove-Item -LiteralPath $item.FullName -Force
        }
    }
}

Write-Host "Cleared $($items.Count) item(s) from $targetDir"
