# Read&Write Desktop E2E Tests

End-to-end UI automation for **Read&Write for Windows** using **FlaUI UIA3**, **.NET 8**, and **NUnit**.
See also: https://docs.google.com/document/d/1UugMxl5LAWuQxMzL9VyZiTpJjn_RbHaPbdvgNyEp08Y/edit?tab=t.0

> **Build agent setup** â€” see [build-agent-ui-testing.md](./build-agent-ui-testing.md) for configuring the interactive desktop session required by UI tests.  
> **Advanced locale/language setup** â€" see [scriptOrder.md](./scriptOrder.md) for copying locale files from RWBuildOutput and switching language profiles.  
> **Common issues** â see [common-issues.md](./common-issues.md) for common problems and fixes.

---

## Setup order

### First-time machine setup (once per agent)

These steps are done manually once when a new agent or developer machine is provisioned. They do not need to be repeated for each pipeline run.

#### 1. Install Read&Write and sign in

Download and install Read&Write from the official installer (or from the pipeline download step — see [Downloading a specific RW version](#downloading-a-specific-rw-version) below). This is required to populate:

- **Registry keys** used by RW at runtime (licence validation, feature flags, etc.)
- **AppData** profile files (`%APPDATA%\Texthelp\ReadAndWrite\12\`) — licence, settings, and sign-in state

After installation, **launch Read&Write and sign in once** with an appropriate account. Once the registry and AppData are populated you do not need to re-install unless sign-in credentials change or new registry keys are required by a newer RW build.

> If a future build introduces new registry keys or changes to the sign-in flow, repeat this step with the relevant installer version.

#### 2. Configure the UI desktop (CI pipeline only)

Ensure the agent has a permanently active interactive desktop session. See [build-agent-ui-testing.md](build-agent-ui-testing.md) for the full setup (auto-logon, lock-screen disable, `disconnect-rdp-keep-session.bat`).

---

### Per-pipeline-run setup

#### 3. Verify the active desktop (CI pipeline only)

```yaml
- task: PowerShell@2
  displayName: 'Verify UI test desktop is active'
  inputs:
    filePath: '$(Build.SourcesDirectory)/scripts/prepare-ui-test-desktop.ps1'
    pwsh: false
```

Locally: confirm you have an active (non-disconnected) RDP or console session.

#### 4. .NET 8 SDK
Download from:
[.NET 8 SDK download](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
dotnet --version   # must be 8.x
```

#### 5. Download and extract RWBuildOutput

Obtain the `RWBuildOutput` artifact from the pipeline and place it at `installers\RWBuildOutput\`, then extract it:

```powershell
.\scripts\prepRWBuildOutput\extract-rwbuildoutput.ps1
```

This provides the repo executable used by the test scripts by default.

#### 6. Restore and build

```powershell
dotnet restore RW.Desktop.E2E.sln
dotnet build RW.Desktop.E2E.sln --configuration Release
```

---

### Downloading a specific RW version

The pipeline includes a download step that can fetch a specific RW installer version. Use this when:

- Setting up a new agent machine (to get the installer for the first-time sign-in step above)
- A build introduces new registry keys or sign-in changes that require re-populating AppData

Configure the version in the pipeline variable group and enable the download step in the pipeline definition.

---

### Read&Write executable — installed vs repo

By default the test scripts use `installers\RWBuildOutput\ReadAndWrite.exe` (the repo build). This is the recommended default for CI.

To use the installed Program Files version instead, set `RW_E2E_RW_EXECUTABLE` before running tests:

```powershell
$env:RW_E2E_RW_EXECUTABLE = "${env:ProgramFiles(x86)}\Texthelp\Read And Write 12\ReadAndWrite.exe"
```

Either executable relies on the registry and AppData populated during the first-time machine setup above.

---

## Running tests

### Option A test scripts (recommended)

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

**Run a host-app group in fast mode:**

Fast mode launches Read&Write and the host app once for the whole group instead of restarting them
around every test. The pipeline does this by default (`runMode`), one group per host app:

```powershell
$env:RW_E2E_RUN_MODE = "fast"
.\scripts\test-scripts\run-tests-with-cleanup.ps1 `
    -TestGroupFiles scripts/test-scripts/test-filters/fast-word-test-filters.txt
```

### Option B dotnet test directly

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

### Option C VS Test Explorer

Right-click any test and select **Run**. `RW_E2E_RW_EXECUTABLE` is resolved automatically from `installers\RWBuildOutput\ReadAndWrite.exe` no environment variable needed.

---

## Environment variables

Most variables have sensible defaults and do not need to be set manually.

| Variable | Default | Notes |
|----------|---------|-------|
| `RW_E2E_RW_EXECUTABLE` | `installers\RWBuildOutput\ReadAndWrite.exe` (repo build) | Set to the Program Files path to use the installed version instead |
| `RW_E2E_UI_TIMEOUT_SEC` | `60` | Increase on slow machines |
| `gptKey` / `OPENAI_API_KEY` | Required only for `AiEyes` vision checks |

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
