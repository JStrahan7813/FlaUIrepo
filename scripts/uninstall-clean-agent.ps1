$ErrorActionPreference = 'Continue' # We want to keep going even if a folder is already gone

Write-Host "--- Starting Full Scrub of Read&Write ---"

# 1. Kill processes to unlock folders
Write-Host "Closing any open instances..."
Get-Process "ReadAndWrite", "Texthelp*", "Notepad" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 2  # Give processes time to fully exit

# 2. Registry-based Uninstall (Faster than WMI)
Write-Host "Checking Registry for Uninstaller..."
$uninstalls = Get-ItemProperty "HKLM:\Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*" ,
                             "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*" -ErrorAction SilentlyContinue

$app = $uninstalls | Where-Object { $_.DisplayName -match "Read&Write" }

if ($app) {
    Write-Host "Found $($app.DisplayName). Running Silent Uninstall..."
    $process = Start-Process "msiexec.exe" -ArgumentList "/x $($app.PSChildName) /qn /norestart" -Wait -NoNewWindow -PassThru
    Write-Host "Uninstall process finished with code: $($process.ExitCode)"
} else {
    Write-Host "No Read&Write installation found in registry"
}

# 3. Scrub Folders (The "Scorched Earth" part)
# Using environment variables ensures this works on any agent/laptop
$pathsToClear = @(
    "$env:AppData\Texthelp",           # Roaming AppData
    "$env:LocalAppData\Texthelp",     # Local AppData
    "${env:ProgramFiles(x86)}\Texthelp" # Program Files
)

foreach ($path in $pathsToClear) {
    if (Test-Path $path) {
        Write-Host "Deleting leftovers: $path"
        Remove-Item -Path $path -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "--- Scrub Complete ---"

# Return success so pipeline doesn't fail on cleanup
exit 0