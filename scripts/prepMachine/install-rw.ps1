# Silently install the Read&Write Workplace self-extracting installer.
# The artifact ReadAndWriteSelfExtractingExe_workplace is read&write.zip, a WinRAR
# SFX (read&write.exe). That SFX extracts and runs the InstallShield setup
# Read&Write.exe (Installer/Build Scripts/config.txt: Setup=Read&Write.exe).
# -s hides the SFX dialog. /s /v"..." is the InstallShield silent MSI install.
# 3010 means success with a reboot requested; the agent is not rebooted.

[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [string]$InstallerDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = if (-not [string]::IsNullOrWhiteSpace($env:BUILD_SOURCESDIRECTORY)) {
    $env:BUILD_SOURCESDIRECTORY
} elseif (-not [string]::IsNullOrWhiteSpace($env:SYSTEM_DEFAULTWORKINGDIRECTORY)) {
    $env:SYSTEM_DEFAULTWORKINGDIRECTORY
} else {
    (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

if ([string]::IsNullOrWhiteSpace($InstallerDirectory)) {
    $InstallerDirectory = Join-Path $repoRoot "installers\RWInstaller"
}

Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Installer directory: $InstallerDirectory" -ForegroundColor Cyan

if (-not (Test-Path -LiteralPath $InstallerDirectory)) {
    throw "Installer directory not found: $InstallerDirectory"
}

function Expand-InstallerZip {
    param(
        [Parameter(Mandatory = $true)][string]$ZipPath,
        [Parameter(Mandatory = $true)][string]$Destination
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $Destination) {
        Remove-Item -LiteralPath $Destination -Recurse -Force
    }
    New-Item -Path $Destination -ItemType Directory -Force | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory($ZipPath, $Destination)
}

function Find-InstallerExecutable {
    param([Parameter(Mandatory = $true)][string]$Root)

    $candidates = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Filter "*.exe" -ErrorAction SilentlyContinue)
    $sfx = $candidates | Where-Object { $_.Name -eq "read&write.exe" } | Select-Object -First 1
    if ($null -ne $sfx) {
        return $sfx
    }

    return $candidates | Where-Object { $_.Name -match "^(setup|Read&Write)\.exe$" } | Select-Object -First 1
}

$installer = Find-InstallerExecutable -Root $InstallerDirectory
if ($null -eq $installer) {
    $zip = Get-ChildItem -LiteralPath $InstallerDirectory -Recurse -File -Filter "*.zip" -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($null -eq $zip) {
        throw "No Read&Write installer exe or zip found under $InstallerDirectory"
    }

    $extracted = Join-Path $InstallerDirectory "extracted"
    Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Extracting $($zip.FullName)" -ForegroundColor Cyan
    if (-not $PSCmdlet.ShouldProcess($zip.FullName, "Extract installer zip")) {
        exit 0
    }
    Expand-InstallerZip -ZipPath $zip.FullName -Destination $extracted
    $installer = Find-InstallerExecutable -Root $extracted
}

if ($null -eq $installer) {
    throw "Extracted installer did not contain read&write.exe or setup.exe."
}

Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Installer: $($installer.FullName)" -ForegroundColor Cyan

$logRoot = if (-not [string]::IsNullOrWhiteSpace($env:AGENT_TEMPDIRECTORY)) {
    $env:AGENT_TEMPDIRECTORY
} else {
    $env:TEMP
}
$logFile = Join-Path $logRoot "rw-install.log"
if ($logFile -match "\s") {
    throw "Install log path contains spaces, which the silent setup command cannot quote: $logFile"
}
if (Test-Path -LiteralPath $logFile) {
    Remove-Item -LiteralPath $logFile -Force
}

# -s hides the WinRAR SFX dialog. /s /v"..." is passed through to the InstallShield setup.
$arguments = "-s /s /v`"/qn REBOOT=ReallySuppress /l*v $logFile`""

Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Silent install. Log: $logFile" -ForegroundColor Cyan
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Arguments: $arguments" -ForegroundColor DarkGray

if (-not $PSCmdlet.ShouldProcess($installer.FullName, "Silently install Read&Write")) {
    exit 0
}

$startInfo = New-Object System.Diagnostics.ProcessStartInfo
$startInfo.FileName = $installer.FullName
$startInfo.Arguments = $arguments
$startInfo.WorkingDirectory = $installer.DirectoryName
$startInfo.UseShellExecute = $false
$process = [System.Diagnostics.Process]::Start($startInfo)
$process.WaitForExit()
$exitCode = $process.ExitCode

if ($exitCode -eq 3010) {
    Write-Warning "Installer finished with 3010 (reboot requested). Continuing without rebooting the agent."
    $exitCode = 0
}

if ($exitCode -ne 0) {
    if (Test-Path -LiteralPath $logFile) {
        Write-Host "----- last lines of $logFile -----" -ForegroundColor Yellow
        Get-Content -LiteralPath $logFile -Tail 80 | ForEach-Object { Write-Host $_ }
    }
    throw "Read&Write installer exited with code $exitCode. See $logFile."
}

function Find-InstalledReadAndWrite {
    $preferred = Join-Path ${env:ProgramFiles(x86)} "Texthelp\Read And Write 12\ReadAndWrite.exe"
    if (Test-Path -LiteralPath $preferred) {
        return $preferred
    }

    $roots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    foreach ($root in $roots) {
        $texthelp = Join-Path $root "Texthelp"
        if (-not (Test-Path -LiteralPath $texthelp)) {
            continue
        }

        $found = Get-ChildItem -LiteralPath $texthelp -Recurse -File -Filter "ReadAndWrite.exe" -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($null -ne $found) {
            return $found.FullName
        }
    }

    return $null
}

$installedExe = Find-InstalledReadAndWrite
if ([string]::IsNullOrWhiteSpace($installedExe)) {
    throw "Installer exited 0 but ReadAndWrite.exe was not found under Program Files\Texthelp."
}

$version = (Get-Item -LiteralPath $installedExe).VersionInfo.FileVersion
Write-Host "[$(Get-Date -Format 'HH:mm:ss')] Installed: $installedExe (file version $version)" -ForegroundColor Green

$env:RW_E2E_RW_EXECUTABLE = $installedExe
Write-Host "##vso[task.setvariable variable=RW_E2E_RW_EXECUTABLE]$installedExe"
exit 0
