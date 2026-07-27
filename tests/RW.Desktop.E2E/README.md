# Read&Write Desktop E2E Tests

End-to-end UI automation for **Read&Write for Windows** using **FlaUI UIA3**, **.NET 8**, and **NUnit**.

> **Build agent setup** â€” see [build-agent-ui-testing.md](../../build-agent-ui-testing.md) for configuring the interactive desktop session required by UI tests.  
> **Advanced locale/language setup** â€” see [scriptOrder.md](../../scriptOrder.md) for copying locale files from RWBuildOutput and switching language profiles.

---

## Setup order

Run these steps once per machine (or at the start of each CI pipeline stage) before running tests.

### 1. Prepare the UI desktop

```yaml
# Azure DevOps pipeline step
- task: PowerShell@2
  displayName: 'Verify UI test desktop is active'
  inputs:
    filePath: '$(Build.SourcesDirectory)/scripts/prepare-ui-test-desktop.ps1'
    pwsh: false
```

Locally: ensure you have an active interactive desktop session (not a disconnected RDP). See [build-agent-ui-testing.md](../../build-agent-ui-testing.md).

### 2. .NET 8 SDK

```powershell
# Verify
dotnet --version   # must be 8.x
```

### 3. Uninstall / clean previous Read&Write

```powershell
.\scripts\prepMachine\uninstall-clean-agent.ps1
```

Kills running processes, runs the MSI uninstall, and scrubs `%APPDATA%\Texthelp`, `%LocalAppData%\Texthelp`, and `Program Files (x86)\Texthelp`.

### 4. Download RWBuildOutput

Obtain the `RWBuildOutput` artifact from the pipeline and place it at `installers\RWBuildOutput\`.

### 5. Extract RWBuildOutput

```powershell
.\scripts\prepRWBuildOutput\extract-rwbuildoutput.ps1
```

### 6. Restore and build

```powershell
dotnet restore RW.Desktop.E2E.sln
dotnet build RW.Desktop.E2E.sln --configuration Release
```

### 7. Prime AppData then copy licence and settings

> **Important — CI sequence after clearing AppData**
>
> After a clean uninstall, `%APPDATA%\Texthelp\ReadAndWrite\12\` does not contain RW's initial files. You must let the executable populate it before copying in the fixture licence and settings, otherwise RW will overwrite them on first launch.
>
> **Step A — run the simple test once:**
> ```powershell
> .\scripts\test-scripts\run-simple-test.ps1
> ```
> This launches Read&Write, which creates its AppData structure. RW will be signed out at this point, but the **signed-out toolbar still appears and the test will pass**.
>
> **Step B — copy fixtures to AppData:**
> ```powershell
> .\scripts\prepRWBuildOutput\copy-fixtures-to-appdata.ps1
> ```
> Overwrites `ReadAndWrite.licence` and `RWSettings.xml` in `%APPDATA%\Texthelp\ReadAndWrite\12\` with the correct fixture files from `data\license-fixtures\`.
>
> You can now run the full test suite and all tests will find RW licensed and configured correctly.

---

> *(Local development — no clean uninstall)*  
> If you are running locally without having cleared AppData you can skip Step A and run `copy-fixtures-to-appdata.ps1` directly.

```powershell
dotnet restore RW.Desktop.E2E.sln
dotnet build RW.Desktop.E2E.sln --configuration Release
```

---

## Running tests

### Option A â€” test scripts (recommended)

**Run the full smoke suite:**

```powershell
.\scripts\test-scripts\run-tests-with-cleanup.ps1 `
    -TestListFile scripts/test-scripts/test-filters/smoke-test-filters.txt `
    -Configuration Release `
    -ConsoleVerbosity detailed `
    -ContinueOnError
```

**Run a single named test:**

```powershell
.\scripts\test-scripts\run-simple-test.ps1
.\scripts\test-scripts\run-dictionary-test.ps1
.\scripts\test-scripts\run-word-dictionary-test.ps1
```

### Option B â€” dotnet test directly

```powershell
# All tests
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj -c Release --settings tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings

# Single test by name (substring match)
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj -c Release `
    --filter "FullyQualifiedName~ReadAndWrite_MainWindow_IsAvailable" `
    --logger "console;verbosity=detailed"

# Skip rebuild
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj -c Release --no-build `
    --filter "FullyQualifiedName~Notepad_SelectWord_DictionaryToolbar_OpensDictionaryDialog"
```

| Filter syntax | Example |
|---------------|---------|
| Method name (substring) | `FullyQualifiedName~ReadAndWrite_MainWindow_IsAvailable` |
| Test class (substring) | `FullyQualifiedName~ReadWriteBasicTests` |
| Exact NUnit name | `Name=ReadAndWrite_MainWindow_IsAvailable` |

### Option C â€” VS Test Explorer

Right-click any test and select **Run**. `RW_E2E_RW_EXECUTABLE` is resolved automatically from `installers\RWBuildOutput\ReadAndWrite.exe` â€” no environment variable needed.

---

## Environment variables

Most variables have sensible defaults and do not need to be set manually.

| Variable | Default | Notes |
|----------|---------|-------|
| `RW_E2E_RW_EXECUTABLE` | Auto-detected from `installers\RWBuildOutput\ReadAndWrite.exe`, then the default install path | Override only for non-standard locations |
| `RW_E2E_UI_TIMEOUT_SEC` | `60` | Increase on slow machines |
| `gptKey` / `OPENAI_API_KEY` | â€” | Required only for `AiEyes` vision checks |

---

## Project layout

| Path | Role |
|------|------|
| `Infrastructure/AppManager.cs` | Owns `Application` instances; launched processes are closed on teardown, attached processes are not. |
| `Infrastructure/RwConfiguration.cs` | Paths, timeouts, env var wiring. |
| `Infrastructure/RwWindowResolver.cs` | Robust attach to Read&Write before UIA is ready. |
| `Infrastructure/RwProcessLookup.cs` | Detect and stop processes by name. |
| `Infrastructure/RwRegistry.cs` | Optional registry reads for settings. |
| `Infrastructure/UiRetry.cs` | FlaUI `Retry`-based wait helpers. |
| `Infrastructure/AiEyes.cs` | Screenshot + OpenAI vision assertion; PNGs saved to `images/` beside the test DLL. |
| `PageObjects/Internal/ReadWriteToolbar.cs` | R&W toolbar page object. |
| `PageObjects/External/NotepadDocument.cs` | Classic Notepad as a lightweight target app. |
| `PageObjects/External/WordDocument.cs` | Word document surface. |
| `Tests/RwTestBase.cs` | STA apartment + `AppManager` lifecycle; `[AllureNUnit]` for Allure. |
| `Tests/RwSharedReadAndWriteTestBase.cs` | Launches R&W with the licence/settings already in AppData, validates toolbar. |
| `data/license-fixtures/Licence_Files/` | Source `.licence` files used by `copy-fixtures-to-appdata.ps1`. |
| `data/license-fixtures/Settings_Files/` | Source `RWSettings.xml` files. |
| `RW.Desktop.E2E.runsettings` | Default run settings (product code, UI timeout). |
| `allureConfig.json` | Allure output directory (repo-root `allure-results/`). |

---

## Allure reports

```powershell
# Generate and open locally (requires JRE + Allure CLI)
allure serve allure-results

# Or generate to a folder
allure generate allure-results -o allure-report --clean
allure open allure-report
```

In Azure DevOps, publish the `allure-results` folder as a pipeline artifact and point the Allure Report extension at it.
