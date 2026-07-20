$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$rwExe = Join-Path $repoRoot "installers\RWBuildOutput\ReadAndWrite.exe"

if (-not (Test-Path $rwExe)) {
  throw "Missing ReadAndWrite.exe at $rwExe"
}

$env:RW_E2E_RW_EXECUTABLE = $rwExe
$env:RW_E2E_UI_TIMEOUT_SEC = "120"

Push-Location $repoRoot
try {
  dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj `
    --settings tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings `
    --filter "FullyQualifiedName~Notepad_SelectWord_DictionaryToolbar_OpensDictionaryDialog" `
    --logger "console;verbosity=minimal" `
    --logger "trx;LogFileName=dictionary-smoke.trx" `
    --results-directory TestResults
}
finally {
  Pop-Location
}

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }