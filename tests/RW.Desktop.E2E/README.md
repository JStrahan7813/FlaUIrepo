# Read&Write Desktop E2E Tests

see: https://docs.google.com/document/d/1UugMxl5LAWuQxMzL9VyZiTpJjn_RbHaPbdvgNyEp08Y/edit?tab=t.0

End-to-end UI automation for **Read&Write for Windows** using **FlaUI UIA3**, **.NET 8**, and **NUnit**. The design matches a multi-app workflow: drive a **target application** (Notepad, Word, Chrome, Edge, etc.) into a ready state, then interact with the **Read&Write toolbar** and related UI.

## Prerequisites

- **Windows** (UI Automation targets the desktop)
- [.NET 8 SDK](https://aka.ms/dotnet/download) — targets **net8.0-windows** (required for FlaUI UIA3 / Accessibility interop).
- **Read&Write** installed or otherwise available; tests that need R&W either attach to a running instance or launch via `RW_E2E_RW_EXECUTABLE`
- **Accessibility Insights for Windows** (recommended) to capture stable **AutomationId** values for selectors

## Build and run

From the repository root:

```powershell
dotnet restore RW.Desktop.E2E.sln
dotnet test RW.Desktop.E2E.sln
```

Or from this folder:

```powershell
dotnet test
```

### Run one test from the command line

Use `--filter` with a name (or substring) so only that test runs. Examples:

```powershell
# From this folder — match test method name
dotnet test --filter "FullyQualifiedName~ReadAndWrite_Window_AiEyes_YesNo"

# From the repository root — point at the project
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj --filter "FullyQualifiedName~ReadAndWrite_Window_AiEyes_YesNo" --logger "console;verbosity=detailed"
```

| Filter | Example |
|--------|---------|
| Method name (substring) | `FullyQualifiedName~ReadAndWrite_MainWindow_IsAvailable` |
| Test class (substring) | `FullyQualifiedName~AiEyesExampleTests` |
| Exact display name (NUnit) | `Name=ReadAndWrite_Window_AiEyes_YesNo` |

Use `--no-build` if you already built and want a faster rerun. Tests marked `[Explicit]` still run when the filter selects them (you are explicitly choosing that test).

### AiEyes screenshots

`AiEyes.CheckAsync` writes PNGs to **`images/`** beside the compiled test assembly (not the project folder on disk), so Visual Studio’s Solution Explorer will not show them under the `.csproj` unless you browse the output directory.

Typical path after a **Debug** build:

`tests/RW.Desktop.E2E/bin/Debug/net8.0-windows/images/<fileName>.png`

If you do not see `images/` yet, run a test that calls `AiEyes.CheckAsync` once; the folder is created on first capture. Older runs may have used `logs/` instead of `images/`.

## Environment variables

| Variable | Purpose |
|----------|---------|
| `RW_E2E_RW_EXECUTABLE` | Overrides the default path. If unset and `C:\Program Files (x86)\Texthelp\Read And Write 12\ReadAndWrite.exe` exists, tests **launch** from there; otherwise they **attach** only. |
| `RW_E2E_LICENSE_FIXTURE_PATH` | Source `.licence` fixture copied into the user license location before each shared R&W test. |
| `RW_E2E_RW_USER_LICENSE_PATH` | Destination path for the injected user license file. Defaults to `%APPDATA%\Texthelp\ReadAndWrite\12\ReadAndWrite.licence`. |
| `RW_E2E_SETTINGS_FIXTURE_PATH` | Source `RWSettings.xml` fixture copied into the user settings location before each shared R&W test. Defaults to `data/license-fixtures/Settings_Files/UK_Workplace_RWSettings.xml` beside the test assembly. |
| `RW_E2E_RW_USER_SETTINGS_PATH` | Destination path for injected settings XML. Defaults to `%APPDATA%\Texthelp\ReadAndWrite\12\RWSettings.xml`. |
| `RW_E2E_RW_LICENSE_FILE` | Optional bootstrap file or folder used by `Infrastructure/RwLicenseBootstrap.cs` (supports `.reg`, `.json`, `.txt`) to import/write ProductCode before startup. |
| `RW_E2E_RW_PRODUCT_CODE` | Optional Product Code written to `HKLM\SOFTWARE\WOW6432Node\Texthelp\ReadAndWrite12\ProductCode` during one-time setup (before R&W startup) so sign-in can be skipped. Requires elevated rights to write HKLM. |
| `RW_E2E_UI_TIMEOUT_SEC` | Default timeout for UI waits (seconds). Falls back to **60** if unset. |
| `gptKey` or `OPENAI_API_KEY` | Optional: **OpenAI** key for `Infrastructure/AiEyes.cs` (same order as `exampleJS/aiFunctions.ts`: `gptKey` first). User/Machine Windows env vars are read if the process env does not have them yet. |

See the repository **README.md** at the workspace root for **how to set** these (terminal, Windows user env, `.runsettings`, Visual Studio, CI). This folder includes **`RW.Desktop.E2E.runsettings`** for `dotnet test --settings`.

### Security: set sensitive env vars manually

Set license and key values **manually** on each developer/test machine (or in CI secret variables) instead of committing them in repository files.

- Do not commit real values for license paths, product codes, or API keys into source-controlled `.runsettings`, `.cs`, `.json`, or scripts.
- Prefer ephemeral session variables for local runs:

```powershell
$env:RW_E2E_LICENSE_FIXTURE_PATH = "C:\path\to\license.licence"
$env:RW_E2E_SETTINGS_FIXTURE_PATH = "C:\path\to\RWSettings.xml"
$env:gptKey = "<secret>"
dotnet test
```

- For persistent local setup, use Windows User/Machine environment variables (System Properties) and keep values outside the repository.
- For CI, store these as secret pipeline variables and map them to environment variables at runtime.

## How license injection works

Shared Read&Write tests (see `Tests/RwSharedReadAndWriteTestBase.cs`) run a deterministic injection/restore cycle:

1. Resolve fixture/source and destination paths from `RwConfiguration`.
2. Inject license fixture: `RwLicenseFixtureSession.Inject(source, destination)` copies the selected `.licence` file into the active user license location.
3. Inject settings fixture (if present): the selected `RWSettings.xml` is copied to the active user settings location using the same backup/restore mechanism.
4. Kill any running `ReadAndWrite` process so startup picks up the newly injected files.
5. Launch R&W, resolve the interactive window, and assert toolbar visibility.
6. Teardown restores previous files (or deletes injected files when no previous file existed).

The injector is safe for repeated runs: it creates a per-run backup when destination files already exist, then restores that original state in `Dispose()`.

## How the toolbar settings XML works

`RWSettings.xml` controls user-level Read&Write behavior, including toolbar composition/startup defaults used by tests.

- Default fixture: `data/license-fixtures/Settings_Files/UK_Workplace_RWSettings.xml` (resolved relative to the built test assembly output).
- Destination default: `%APPDATA%\Texthelp\ReadAndWrite\12\RWSettings.xml`.
- Override source with `RW_E2E_SETTINGS_FIXTURE_PATH` when you need locale/profile-specific toolbar behavior (for example US/AU variants).
- Override destination with `RW_E2E_RW_USER_SETTINGS_PATH` only when your environment uses a non-standard RW profile path.

Practical impact: tests always start Read&Write after settings injection, so the toolbar is validated against a known XML configuration rather than whatever a prior manual session left behind.

## Allure Report 

Tests use **[Allure.NUnit](https://www.nuget.org/packages/Allure.NUnit)**. The adapter writes result files under the repository root **`allure-results/`** (see `allureConfig.json`, copied next to the test assembly on build).

**Local HTML report:** install a [JRE](https://adoptium.net/) and the [Allure command-line](https://allurereport.org/docs/install/), then from the repository root after a test run:

```powershell
allure generate allure-results -o allure-report --clean
allure open allure-report
```

Or in one step: `allure serve allure-results` (generates a temp report and opens the browser).

**Azure DevOps:** publish the **`allure-results`** folder (or its contents) as a pipeline artifact and point the [Allure Report](https://marketplace.visualstudio.com/items?itemName=qameta.allure-azure-pipelines) (or your org’s equivalent) at that artifact so the job shows the report in the ADO UI.

Optional: add an `environment.properties` file into `allure-results` before `allure generate` to record OS/.NET versions; see [Allure environment file](https://allurereport.org/docs/how-it-works-environment-file/).

## Project layout

| Path | Role |
|------|------|
| `Infrastructure/AppManager.cs` | Owns `Application` instances: **launched** processes are closed on fixture teardown; **attached** processes (typical for R&W) are not killed. |
| `Infrastructure/UiRetry.cs` | Waits built on FlaUI `Retry` (avoid raw `Thread.Sleep`). |
| `Infrastructure/WindowFocus.cs` | `Focus` + `SetForeground` before interactions. |
| `Infrastructure/RwConfiguration.cs` | Paths, timeouts, env wiring. |
| `Infrastructure/RwWindowResolver.cs` | Robust attach to Read&Write when main-window UIA is not ready yet. |
| `Infrastructure/RwProcessLookup.cs` | Helpers to detect or stop processes by name. |
| `Infrastructure/RwRegistry.cs` | Optional registry reads for settings when UI is too slow. |
| `Infrastructure/AiEyes.cs` | FlaUI element screenshot + OpenAI vision question; PNGs saved under `images/` next to the test DLL (see **AiEyes screenshots** below). |
| `PageObjects/Internal/ReadWriteToolbar.cs` | R&W UI (e.g. toolbar). **Update AutomationId placeholders** using Accessibility Insights. |
| `PageObjects/External/NotepadDocument.cs` | Classic Notepad as a lightweight target app. |
| `PageObjects/External/WordDocument.cs` | Word document surface (structure varies by version). |
| `PageObjects/External/ChromeBrowser.cs` | Chrome window helpers (refine selectors per build). |
| `allureConfig.json` | Allure output directory (defaults to repo-root `allure-results/`). |
| `Tests/RwTestBase.cs` | **STA** apartment + `AppManager` lifecycle per test; `[AllureNUnit]` for Allure. |
| `Tests/Smoke/ReadWriteBasicTests.cs` | Smoke tests (R&W main window; Notepad + Dictionary flow). |
| `Tests/Smoke/AiEyesExampleTests.cs` | **Explicit** example of `AiEyes.CheckAsync` (requires API key). |

## Infrastructure In Plain English

The `Infrastructure/` folder is the support team for the tests. These files are not the test steps themselves. They help the tests start apps, find windows, wait for UI, manage license/setup files, and clean up afterward.

| File | Plain-English purpose |
|------|-----------------------|
| `Infrastructure/AppManager.cs` | Opens apps like Read&Write and Notepad, keeps track of what the test started, and closes those apps at the end. |
| `Infrastructure/RwConfiguration.cs` | The main settings file. It reads paths, timeouts, and environment variables used by the tests. |
| `Infrastructure/RwExecutableConfigSession.cs` | Temporarily swaps in a special Read&Write config file for a test, then restores the original file afterward. |
| `Infrastructure/RwLicenseBootstrap.cs` | Reads license information from a file before startup. This supports file-driven licensing/bootstrap scenarios. |
| `Infrastructure/RwLicenseFixtureSession.cs` | Copies a chosen fixture file into place before a test, then restores or removes it afterward. Used for both license and RW settings fixtures. |
| `Infrastructure/RwProcessLookup.cs` | Checks whether a process is running and can stop it if the test needs a clean start. |
| `Infrastructure/RwRegistry.cs` | Reads or writes Read&Write registry values when the test needs to use Windows registry settings directly. |
| `Infrastructure/RwSharedReadAndWriteSession.cs` | Lets a group of tests share one Read&Write app session instead of launching it again for every single test. |
| `Infrastructure/RwWindowResolver.cs` | Finds the real usable Read&Write window when Windows/UI Automation is slow or the obvious window is not the right one. |
| `Infrastructure/UiRetry.cs` | Keeps checking for UI elements until they appear, instead of relying on fixed sleeps. |
| `Infrastructure/WindowFocus.cs` | Brings the correct window to the front so clicks and typing go to the right place. |
| `Infrastructure/AiEyes.cs` | Takes screenshots and can optionally ask an AI vision model questions about what is visible. |

Typical setup flow:

1. `RwConfiguration` reads settings and paths.
2. `RwLicenseFixtureSession` or `RwLicenseBootstrap` prepares the license/setup state, including the default UK workplace RW settings fixture for full toolbar startup.
3. `RwProcessLookup` clears old processes if needed.
4. `AppManager` launches or attaches to the apps.
5. `RwWindowResolver` finds the correct window.
6. `WindowFocus` makes sure the right window is active.
7. `UiRetry` waits for buttons and panels to actually be ready.
8. `AiEyes` can capture screenshots if the test needs image evidence or vision-based checks.

## Design notes

- **UIA3 only** — Use FlaUI’s UIA3 stack for modern WPF/Electron-style UI.
- **STA threading** — Fixtures use `[Apartment(ApartmentState.STA)]` for reliable UI Automation on Windows.
- **Page object split** — **Internal** = R&W; **External** = host apps. Prefer verifying the target app is ready before using the toolbar.
- **Selectors** — Prefer **AutomationId**, then **Name**, then class/help text; localize names carefully.
- **Flaky timing** — Use `Retry` / `Wait` patterns from FlaUI rather than fixed sleeps.

## Extending tests

1. Capture real **AutomationId** (and backup selectors) with Accessibility Insights.
2. Add or extend page objects under `PageObjects/Internal` or `PageObjects/External`.
3. Implement scenarios in order: **target app ready** → **focus/window order** → **R&W actions** (e.g. prediction lists, TTS via visible highlight when audio is not asserted in CI, spell-check / Check It flows in Word).

## Related documentation

- **Day-to-day test changes** (add/modify tests, page objects, FlaUI patterns): `.cursor/skills/maintain-rw-e2e-tests/SKILL.md`
- **Stack and R&W domain context** (FlaUI, multi-app orchestration): `.cursor/skills/test_framework_creator/skill.md`

Both paths are relative to the repository root (if present in your tree).
