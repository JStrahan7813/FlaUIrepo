namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Paths and process names for Read&amp;Write and target apps.
/// Override via <c>RW_E2E_RW_EXECUTABLE</c> for non-default installs or CI.
/// </summary>
public static class RwConfiguration
{
    public const string ReadAndWriteProcessName = "ReadAndWrite";

    /// <summary>
    /// Typical per-machine install folder for Read&amp;Write 12 (x86). The executable file name may differ by build; override with <c>RW_E2E_RW_EXECUTABLE</c> if needed.
    /// </summary>
    public const string DefaultReadAndWriteInstallDirectory =
        @"C:\Program Files (x86)\Texthelp\Read And Write 12";

    /// <summary>Default EXE name under <see cref="DefaultReadAndWriteInstallDirectory"/>; change env if your build uses another name.</summary>
    public const string DefaultReadAndWriteExecutableFileName = "ReadAndWrite.exe";

    /// <summary>
    /// Full path used to <strong>launch</strong> Read&amp;Write when it is not already running.
    /// Order: <c>RW_E2E_RW_EXECUTABLE</c> if set; otherwise, if <see cref="DefaultReadAndWriteExecutablePath"/> exists on disk, that path; otherwise <c>null</c> (tests attach only to an already-running instance).
    /// </summary>
    public static string? ReadAndWriteExecutablePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_RW_EXECUTABLE");
            if (!string.IsNullOrWhiteSpace(env))
                return env.Trim();

            return File.Exists(DefaultReadAndWriteExecutablePath)
                ? DefaultReadAndWriteExecutablePath
                : null;
        }
    }

    /// <summary>Combined default install path (not necessarily present on every machine).</summary>
    public static string DefaultReadAndWriteExecutablePath =>
        Path.Combine(DefaultReadAndWriteInstallDirectory, DefaultReadAndWriteExecutableFileName);

    /// <summary>Default UI wait when <c>RW_E2E_UI_TIMEOUT_SEC</c> is unset (e.g. slow Read&amp;Write toolbar load).</summary>
    public const int DefaultUiTimeoutSeconds = 60;

    public static TimeSpan DefaultUiTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_UI_TIMEOUT_SEC"), out var s) ? s : DefaultUiTimeoutSeconds);

    /// <summary>
    /// Default timeout for Read&amp;Write toolbar visibility checks.
    /// Override via <c>RW_E2E_TOOLBAR_TIMEOUT_SEC</c>.
    /// </summary>
    public const int DefaultToolbarTimeoutSeconds = 120;

    public static TimeSpan ToolbarUiTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_TOOLBAR_TIMEOUT_SEC"), out var s) ? s : DefaultToolbarTimeoutSeconds);

    /// <summary>
    /// How long to wait for the Read&amp;Write process to expose a UIA-accessible window after launch.
    /// Defaults to 2× <see cref="DefaultUiTimeout"/> because a cold-start on CI can take close to
    /// <see cref="DefaultUiTimeoutSeconds"/> before the main window handle appears.
    /// Override via <c>RW_E2E_LAUNCH_TIMEOUT_SEC</c>.
    /// </summary>
    public static TimeSpan RwLaunchTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_LAUNCH_TIMEOUT_SEC"), out var s) ? s : DefaultUiTimeout.TotalSeconds * 2);

    public static TimeSpan ShortUiPoll => TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Continuous clean period required after cleanup before launching Read&amp;Write.
    /// Override via <c>RW_E2E_POST_CLEANUP_SETTLE_SEC</c>.
    /// </summary>
    public const int DefaultPostCleanupSettleSeconds = 3;

    public static TimeSpan PostCleanupSettleWindow => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_POST_CLEANUP_SETTLE_SEC"), out var s)
            ? s
            : DefaultPostCleanupSettleSeconds);

    /// <summary>
    /// Maximum time to wait for post-cleanup process stabilization before continuing.
    /// Override via <c>RW_E2E_POST_CLEANUP_TIMEOUT_SEC</c>.
    /// </summary>
    public const int DefaultPostCleanupTimeoutSeconds = 30;

    public static TimeSpan PostCleanupSettleTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_POST_CLEANUP_TIMEOUT_SEC"), out var s)
            ? s
            : DefaultPostCleanupTimeoutSeconds);

    /// <summary>
    /// Full path to the Microsoft Word executable (WINWORD.EXE) used by UI tests.
    /// Override via <c>RW_E2E_WORD_EXE</c>.
    /// </summary>
    public static string? WordExecutablePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_WORD_EXE");
            if (!string.IsNullOrWhiteSpace(env))
            {
                var expanded = Environment.ExpandEnvironmentVariables(env.Trim());
                if (File.Exists(expanded))
                    return expanded;
            }

            // Common Office 365 / 2016+ x64 and x86 install locations.
            string[] candidates =
            [
                @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE",
                @"C:\Program Files (x86)\Microsoft Office\root\Office16\WINWORD.EXE",
                @"C:\Program Files\Microsoft Office\Office16\WINWORD.EXE",
                @"C:\Program Files (x86)\Microsoft Office\Office16\WINWORD.EXE",
            ];

            return candidates.FirstOrDefault(File.Exists);
        }
    }

    /// <summary>
    /// Default timeout for Word launch/attach.
    /// Override via <c>RW_E2E_WORD_LAUNCH_TIMEOUT_SEC</c>.
    /// </summary>
    public const int DefaultWordLaunchTimeoutSeconds = 60;

    public static TimeSpan WordLaunchTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_WORD_LAUNCH_TIMEOUT_SEC"), out var s)
            ? s
            : DefaultWordLaunchTimeoutSeconds);

    /// <summary>
    /// Default timeout for Notepad launch/attach in CI where app handoff can be slow.
    /// Override via <c>RW_E2E_NOTEPAD_LAUNCH_TIMEOUT_SEC</c>.
    /// </summary>
    public const int DefaultNotepadLaunchTimeoutSeconds = 60;

    public static TimeSpan NotepadLaunchTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_NOTEPAD_LAUNCH_TIMEOUT_SEC"), out var s)
            ? s
            : DefaultNotepadLaunchTimeoutSeconds);

    /// <summary>
    /// Full path to Notepad executable used by UI tests.
    /// Order: <c>RW_E2E_NOTEPAD_EXE</c>, then System32 Notepad, then Sysnative Notepad fallback.
    /// </summary>
    public static string? NotepadExecutablePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_NOTEPAD_EXE");
            if (!string.IsNullOrWhiteSpace(env))
            {
                var expanded = Environment.ExpandEnvironmentVariables(env.Trim());
                if (File.Exists(expanded))
                    return expanded;
            }

            var system32 = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            if (File.Exists(system32))
                return system32;

            // 32-bit test hosts on 64-bit Windows may need Sysnative to bypass redirection.
            if (OperatingSystem.IsWindows() && !Environment.Is64BitProcess && Environment.Is64BitOperatingSystem)
            {
                var sysnative = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "Sysnative",
                    "notepad.exe");
                if (File.Exists(sysnative))
                    return sysnative;
            }

            return null;
        }
    }

    /// <summary>
    /// Source fixture file copied into the user license location before each shared R&amp;W test.
    /// </summary>
    public static string? ReadAndWriteLicenseFixturePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_LICENSE_FIXTURE_PATH");
            return string.IsNullOrWhiteSpace(env) ? null : Environment.ExpandEnvironmentVariables(env.Trim());
        }
    }

    /// <summary>
    /// Source settings XML copied into the user settings location before each shared R&amp;W test.
    /// Defaults to <c>UK_Workplace_RWSettings.xml</c> from the data folder next to the test assembly.
    /// Override with <c>RW_E2E_SETTINGS_FIXTURE_PATH</c>.
    /// </summary>
    public static string ReadAndWriteSettingsFixturePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_SETTINGS_FIXTURE_PATH");
            if (!string.IsNullOrWhiteSpace(env))
                return Environment.ExpandEnvironmentVariables(env.Trim());

            return Path.Combine(AppContext.BaseDirectory,
                "data", "license-fixtures", "Settings_Files", "UK_Workplace_RWSettings.xml");
        }
    }

    /// <summary>
    /// Destination settings XML path that receives the configured fixture before each test.
    /// Defaults to the standard per-user RW settings location.
    /// Override with <c>RW_E2E_RW_USER_SETTINGS_PATH</c>.
    /// </summary>
    public static string ReadAndWriteUserSettingsPath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_RW_USER_SETTINGS_PATH");
            if (!string.IsNullOrWhiteSpace(env))
                return Environment.ExpandEnvironmentVariables(env.Trim());

            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "Texthelp", "ReadAndWrite", "12", "RWSettings.xml");
        }
    }

    /// <summary>
    /// Destination user-license file path that receives the configured fixture for each test.
    /// </summary>
    public static string? ReadAndWriteUserLicensePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_RW_USER_LICENSE_PATH");
            if (!string.IsNullOrWhiteSpace(env))
                return Environment.ExpandEnvironmentVariables(env.Trim());

            // Default: standard per-user RW licence location, works on any machine.
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "Texthelp", "ReadAndWrite", "12", "ReadAndWrite.licence");
        }
    }

    /// <summary>
    /// Optional path used by <see cref="RwLicenseBootstrap"/>.
    /// Can point to a file or directory containing a supported license file.
    /// </summary>
    public static string? ReadAndWriteLicenseFilePath
    {
        get
        {
            var env = GetEnvironmentVariableFromAllScopes("RW_E2E_RW_LICENSE_FILE");
            return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
        }
    }

    /// <summary>
    /// Optional ProductCode value written to HKLM\SOFTWARE\WOW6432Node\Texthelp\ReadAndWrite12\ProductCode
    /// before Read&amp;Write startup for registry-key bootstrap scenarios.
    /// </summary>
    public static string? ReadAndWriteProductCode
    {
        get
        {
            var env = GetEnvironmentVariableFromAllScopes("RW_E2E_RW_PRODUCT_CODE");
            return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
        }
    }

    /// <summary>
    /// OpenAI API key for <see cref="AiEyes"/> vision checks. Same names as the JS example (<c>process.env.gptKey</c>):
    /// <c>gptKey</c> first, then <c>OPENAI_API_KEY</c>. On Windows, also reads User/Machine persisted variables
    /// (System Properties → Environment Variables) when the current process block does not yet include them.
    /// </summary>
    public static string? OpenAiApiKey
    {
        get
        {
            var g = GetEnvironmentVariableFromAllScopes("gptKey");
            if (!string.IsNullOrWhiteSpace(g))
                return g.Trim();
            var a = GetEnvironmentVariableFromAllScopes("OPENAI_API_KEY");
            return string.IsNullOrWhiteSpace(a) ? null : a.Trim();
        }
    }

    /// <summary>
    /// Current process env first, then Windows User and Machine registry-backed definitions.
    /// </summary>
    private static string? GetEnvironmentVariableFromAllScopes(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrWhiteSpace(v))
            return v;

        if (!OperatingSystem.IsWindows())
            return null;

        v = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        if (!string.IsNullOrWhiteSpace(v))
            return v;

        return Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);
    }
}
