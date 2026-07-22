# Read & Write Desktop E2E Test Setup

## Environment Variables

Before running tests, set the following environment variables:

### Required

#### `RW_E2E_LICENSE_FIXTURE_PATH`
Path to the Read & Write licence file to use for testing.

**Example:**
```powershell
$env:RW_E2E_LICENSE_FIXTURE_PATH = "C:\Read Write Windows Automation\FlaUI RW Desktop Example\tests\RW.Desktop.E2E\data\license-fixtures\Licence_Files\DQ43VUK9_WP_UK_Single_Perpetual_New.licence"
```

**Available licence files** (in `data/license-fixtures/Licence_Files/`):
- `DQ43VUK9_WP_UK_Single_Perpetual_New.licence` — UK, single user, perpetual (new)
- `7KN4AVWJ_WP_UK_Single_Perpetual_Expired.licence` — UK, expired
- `6BZ8UTFL_WP_US_Single_Perpetual.licence` — US, single user
- `B64TCYWN_WP_US_Single_Perpetual_Expired.licence` — US, expired
- And others in that folder for different locales, groups, and scenarios

Choose the licence that matches your test scenario.

### Optional

#### `RW_E2E_RW_USER_LICENSE_PATH`
Destination path where the licence fixture is copied before each test. Defaults to:
```
%APPDATA%\Texthelp\ReadAndWrite\12\ReadAndWrite.licence
```

Only set this if your Read & Write installation uses a non-standard licence location.

#### `RW_E2E_SETTINGS_FIXTURE_PATH`
Path to the Read & Write settings XML to use. Defaults to:
```
data/license-fixtures/Settings_Files/UK_Workplace_RWSettings.xml
```

Set this to use a different settings file (e.g., `US_RWSettings.xml`, `AU_RWSettings.xml`).

#### `RW_E2E_RW_EXECUTABLE`
Full path to `ReadAndWrite.exe`. Defaults to:
```
C:\Program Files (x86)\Texthelp\Read And Write 12\ReadAndWrite.exe
```

Only override if Read & Write is installed in a non-default location.

## Running Tests

### From Terminal (Windows PowerShell)

Set env vars and run:
```powershell
$env:RW_E2E_LICENSE_FIXTURE_PATH = "C:\path\to\licence\file.licence"
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj --settings tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings
```

### With TRX Reporting (for Azure DevOps pipelines)

```powershell
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj --settings tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings --logger "trx" --logger "console;verbosity=detailed"
```

Test results will be generated in `TestResults/`.

### Filtering Tests

Run a specific test:
```powershell
dotnet test tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj --settings tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings --filter "FullyQualifiedName~Notepad_SelectWord_DictionaryToolbar_OpensDictionaryDialog"
```

## Test Flow

1. **Fixture Injection** — Licence and settings XML files copied to Read & Write user directories
2. **Process Cleanup** — Any running Read & Write instance is terminated
3. **Launch** — Fresh Read & Write instance launches with injected fixtures
4. **Test Execution** — Test runs (e.g., Notepad interaction with toolbar)
5. **Cleanup** — Read & Write closed, fixtures restored to original state

## Allure Reporting

Test evidence (screenshots, logs) is captured and published to Allure reports via the `Allure.NUnit` integration. Reports are generated in `allure-results/`.
