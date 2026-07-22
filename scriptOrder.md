# Script Order

Basic order for preparing and running RW desktop UI tests.

1. Extract RWBuildOutput to installers/RWBuildOutput.
   - `./scripts/extract-rwbuildoutput.ps1`
2. Snapshot Locale into Locale-temp (run after each new RWBuildOutput extract).
   - `./scripts/copy-locale-temp.ps1`
3. Set active locale in installers/RWBuildOutput/Locale (defaults to UK).
   - `./scripts/set-locale-folder.ps1`
   - Optional locale: `./scripts/set-locale-folder.ps1 -LocaleName US`
4. Set license for the target locale LocalAdmin folder.
   - `./scripts/set-locale-license.ps1`
   - Optional license: `./scripts/set-locale-license.ps1 -LicenseSource ReadAndWrite.licence`
5. Set RWSettings for the target locale LocalAdmin folder.
   - `./scripts/set-locale-settings.ps1`
   - Optional settings source: `./scripts/set-locale-settings.ps1 -SettingsSource RWSettings.xml`
6. Clear RW roaming profile state for a clean test run.
   - `./scripts/clear-rw-appdata.ps1`
7. Copy locale profile files (ReadAndWrite.licence + RWSettings.xml) into AppData.
   - `./scripts/copy-locale-profile-to-appdata.ps1`
8. Run simple smoke test.
   - `dotnet test ./tests/RW.Desktop.E2E/RW.Desktop.E2E.csproj --filter "ReadAndWrite_MainWindow_IsAvailable"`

## Notes

- Use `-WhatIf` with setup scripts to preview changes.
- Run steps 3 and 4 again any time you need to switch locale or license during a test session.
