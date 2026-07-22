# Clean up processes before running tests
# Ensures a clean state for test execution

Write-Host "=== Cleaning processes before tests ==="

# Kill any lingering processes from previous runs
$processesToKill = @("ReadAndWrite", "Notepad")

foreach ($processName in $processesToKill) {
    $processes = Get-Process -Name $processName -ErrorAction SilentlyContinue
    if ($processes) {
        Write-Host "Found $($processes.Count) $processName process(es) - killing..."
        $processes | Stop-Process -Force -ErrorAction SilentlyContinue
    } else {
        Write-Host "No $processName processes found"
    }
}

# Wait longer for processes to fully terminate
Write-Host "Waiting for processes to fully terminate..."
Start-Sleep -Seconds 10

# Double-check and force kill any stragglers
Write-Host "Verifying clean state..."
$remainingProcesses = Get-Process "ReadAndWrite", "Notepad" -ErrorAction SilentlyContinue
if ($remainingProcesses) {
    Write-Warning "Found $($remainingProcesses.Count) stubborn process(es), force killing again..."
    $remainingProcesses | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 5
    
    # Final check
    $stillRemaining = Get-Process "ReadAndWrite", "Notepad" -ErrorAction SilentlyContinue
    if ($stillRemaining) {
        Write-Error "CRITICAL: Processes still running after cleanup: $($stillRemaining.Name -join ', ')"
        exit 1
    }
}

Write-Host "All processes cleaned successfully" -ForegroundColor Green
Write-Host "=== Ready for test execution ===" -ForegroundColor Green
