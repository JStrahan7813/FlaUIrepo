# Run a simple Read&Write smoke test

# Set up license path
& "$PSScriptRoot\..\licenceLocalRepo.ps1"

$testProject = "$PSScriptRoot\..\..\tests\RW.Desktop.E2E\RW.Desktop.E2E.csproj"
$testFilter = "ReadWriteBasicTests.ReadAndWrite_MainWindow_IsAvailable"

Write-Host "Running simple toolbar availability test..."

$output = & dotnet test $testProject --filter "FullyQualifiedName~$testFilter" --logger "console;verbosity=normal" 2>&1
$output | ForEach-Object { Write-Host $_ }
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    Write-Host "Test failed" -ForegroundColor Red
    exit 1
}

# dotnet test exits 0 even when tests are skipped; treat skipped as failure
if ($output -match "Skipped:\s+[1-9]") {
    Write-Host "Test failed - one or more tests were skipped" -ForegroundColor Red
    exit 1
}

Write-Host "Test passed" -ForegroundColor Green
