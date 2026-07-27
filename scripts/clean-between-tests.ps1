# Clean up between tests
# Ensures each test starts with a clean slate

Write-Host "=== Cleaning up between tests ==="

# Kill any processes from the previous test
# chrome is included to close the sign-in browser window that RW opens on first launch
# after a clean AppData (e.g. after uninstall-clean-agent.ps1 in CI)
$processesToKill = @("ReadAndWrite", "Notepad", "chrome")

foreach ($processName in $processesToKill) {
    $processes = Get-Process -Name $processName -ErrorAction SilentlyContinue
    if ($processes) {
        Write-Host "Cleaning up $($processes.Count) $processName process(es) from previous test..."
        $processes | Stop-Process -Force -ErrorAction SilentlyContinue
    }
}

# Wait for full cleanup
Write-Host "Waiting for processes to fully terminate..."
Start-Sleep -Seconds 10

# Verify cleanup
$remaining = Get-Process "ReadAndWrite", "Notepad", "chrome" -ErrorAction SilentlyContinue
if ($remaining) {
    Write-Warning "Retrying cleanup for stubborn processes..."
    $remaining | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 5
}

Write-Host "Cleanup complete, ready for next test" -ForegroundColor Green
Write-Host "=== Proceeding to next test ===" -ForegroundColor Green
