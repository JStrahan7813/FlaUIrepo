Place your Read&Write license fixture files in this folder.

Recommended:
- Keep one file per scenario (for example: signed-in.dat, expired.dat).
- Configure the file to copy with RW_E2E_LICENSE_FIXTURE_PATH in RW.Desktop.E2E.runsettings.
- The test setup copies the chosen fixture to RW_E2E_RW_USER_LICENSE_PATH before each test and restores/removes it on teardown.
