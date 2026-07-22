# Check for existing Read&Write installation and uninstall if found before installing new version
Write-Host "Searching for existing Read&Write installation..."

# Fast method: Query registry instead of Win32_Product (which is very slow)
$uninstallPaths = @(
    "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*",
    "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*"
)

$app = Get-ItemProperty $uninstallPaths -ErrorAction SilentlyContinue | 
    Where-Object { $_.DisplayName -match "Read.?Write" } | 
    Select-Object -First 1

if ($app) {
    Write-Host "Found: $($app.DisplayName)"
    
    if ($app.UninstallString) {
        Write-Host "Uninstalling..."
        
        # Extract GUID from uninstall string
        if ($app.UninstallString -match "(\{[A-F0-9-]+\})") {
            $guid = $matches[1]
            $process = Start-Process "msiexec.exe" -ArgumentList "/x $guid /qn /norestart" -Wait -NoNewWindow -PassThru
            
            if ($process.ExitCode -eq 0) {
                Write-Host "Uninstalled successfully" -ForegroundColor Green
            } else {
                Write-Warning "Uninstall finished with exit code $($process.ExitCode)"
            }
        } else {
            Write-Warning "Could not parse uninstall string: $($app.UninstallString)"
        }
    } else {
        Write-Warning "No uninstall string found"
    }
} else {
    Write-Host "Read&Write is not installed"
}
