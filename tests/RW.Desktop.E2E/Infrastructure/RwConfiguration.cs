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
    /// Order: <c>RW_E2E_RW_EXECUTABLE</c> if set; otherwise <c>installers\RWBuildOutput\ReadAndWrite.exe</c>
    /// relative to the repository root (located by walking up from the test assembly); otherwise the default
    /// per-machine install path if present; otherwise <c>null</c> (tests attach only to an already-running instance).
    /// </summary>
    public static string? ReadAndWriteExecutablePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_RW_EXECUTABLE");
            if (!string.IsNullOrWhiteSpace(env))
                return env.Trim();

            var buildOutput = FindFileFromAssemblyRoot(@"installers\RWBuildOutput\ReadAndWrite.exe");
            if (buildOutput != null)
                return buildOutput;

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
    /// Pause between simulated keystrokes when a test must type character by character rather than
    /// paste (see <see cref="PageObjects.External.WordDocument.TypeTextWithKeystrokes"/>).
    /// Read&amp;Write rebuilds its prediction list from a low-level keyboard hook, and typing faster
    /// than it can process leaves the panel showing suggestions for an earlier prefix.
    /// Override via <c>RW_E2E_KEYSTROKE_INTERVAL_MS</c>.
    /// </summary>
    public const int DefaultKeystrokeIntervalMilliseconds = 150;

    public static TimeSpan KeystrokeInterval => TimeSpan.FromMilliseconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_KEYSTROKE_INTERVAL_MS"), out var ms) && ms >= 0
            ? ms
            : DefaultKeystrokeIntervalMilliseconds);

    /// <summary>
    /// How often to sample the target document while Read&amp;Write is speaking.
    /// Override via <c>RW_E2E_SPEECH_POLL_MS</c>.
    /// </summary>
    /// <remarks>
    /// This has to be shorter than a spoken word, because the tracking highlight is only observable
    /// while it is on a given word — sampling slower than the voice means never seeing it move.
    /// It cannot be much shorter either: each sample is a cross-process COM call to the same Word
    /// instance Read&amp;Write is driving, and hammering it produces
    /// <c>RPC_E_SERVERCALL_RETRYLATER</c> rather than more data.
    /// </remarks>
    public const int DefaultSpeechPollMilliseconds = 100;

    public static TimeSpan SpeechPoll => TimeSpan.FromMilliseconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_SPEECH_POLL_MS"), out var ms) && ms > 0
            ? ms
            : DefaultSpeechPollMilliseconds);

    /// <summary>
    /// How long to wait for speech to start and the tracking highlight to appear.
    /// Override via <c>RW_E2E_SPEECH_TIMEOUT_SEC</c>.
    /// </summary>
    /// <remarks>
    /// Generous because it covers the whole cold path: Read&amp;Write resolving Word as the target
    /// window, loading the configured voice, and producing the first speech event. A timeout here
    /// usually means no voice or no audio endpoint on the desktop, not a slow one.
    /// </remarks>
    public const int DefaultSpeechTimeoutSeconds = 45;

    public static TimeSpan SpeechTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_SPEECH_TIMEOUT_SEC"), out var s) && s > 0
            ? s
            : DefaultSpeechTimeoutSeconds);

    /// <summary>
    /// Budget for Screenshot Reader to recognise the captured image and open its result window.
    /// Override via <c>RW_E2E_SCREENSHOT_OCR_TIMEOUT_SEC</c>.
    /// </summary>
    /// <remarks>
    /// Generous because it covers the whole path: the ABBYY engine starting up on the run's first
    /// capture, recognition on Read&amp;Write's UI thread, and then speech — the result window is
    /// created by the first speech highlight event, so a machine with no voice or no audio endpoint
    /// never opens it at all.
    /// </remarks>
    public const int DefaultScreenshotOcrTimeoutSeconds = 90;

    public static TimeSpan ScreenshotOcrTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_SCREENSHOT_OCR_TIMEOUT_SEC"), out var s) && s > 0
            ? s
            : DefaultScreenshotOcrTimeoutSeconds);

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
    /// Per-user Read&amp;Write profile directory — where
    /// <c>copy-locale-profile-to-appdata.ps1</c> stages the licence and settings, and where
    /// Read&amp;Write reads them from.
    /// </summary>
    public static string ReadAndWriteUserProfileDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Texthelp",
        "ReadAndWrite",
        "12");

    /// <summary>
    /// Expected location of the user licence file placed by <c>copy-locale-profile-to-appdata.ps1</c>.
    /// Used for diagnostics — tests do not inject or manage this file.
    /// </summary>
    public static string? ReadAndWriteUserLicensePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_RW_USER_LICENSE_PATH");
            if (!string.IsNullOrWhiteSpace(env))
                return Environment.ExpandEnvironmentVariables(env.Trim());

            // Default: standard per-user RW licence location, works on any machine.
            return Path.Combine(ReadAndWriteUserProfileDirectory, "ReadAndWrite.licence");
        }
    }

    /// <summary>
    /// The settings profile Read&amp;Write actually reads. Its contents decide which toolbar buttons
    /// exist and how speech highlighting behaves — see
    /// <see cref="RwSpeechProfile"/>.
    /// </summary>
    public static string ReadAndWriteUserSettingsPath =>
        Path.Combine(ReadAndWriteUserProfileDirectory, "RWSettings.xml");

    /// <summary>
    /// When <c>true</c> (default), <see cref="AiEyes"/> fails the test when no OpenAI API key is configured.
    /// Set <c>RW_E2E_REQUIRE_AI_KEY=false</c> to skip vision checks instead (e.g. ad-hoc debugging on a CI agent).
    /// </summary>
    public static bool RequireAiKey =>
        !string.Equals(Environment.GetEnvironmentVariable("RW_E2E_REQUIRE_AI_KEY"), "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// When <c>true</c>, Read&amp;Write and the host app are launched once and shared by every test in
    /// the run instead of being restarted around each one. Set <c>RW_E2E_RUN_MODE=fast</c> to opt in;
    /// only worth it for a run grouped by host app, as the pipeline's fast mode does.
    /// </summary>
    public static bool IsFastRunMode =>
        string.Equals(Environment.GetEnvironmentVariable("RW_E2E_RUN_MODE"), "fast", StringComparison.OrdinalIgnoreCase);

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
    /// Walks up from <see cref="AppContext.BaseDirectory"/> until a file matching
    /// <paramref name="repoRelativePath"/> is found, then returns its full path.
    /// Returns <c>null</c> if the file is not found at any ancestor level.
    /// </summary>
    private static string? FindFileFromAssemblyRoot(string repoRelativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, repoRelativePath);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    /// <summary>
    /// Full path to the Google Chrome executable used by UI tests.
    /// Requires the Read&amp;Write Desktop Support extension (id: ofdopmlmgifpfkijadehmhjccbefaeec)
    /// to already be installed in the Chrome profile on the test machine.
    /// Override via <c>RW_E2E_CHROME_EXE</c>.
    /// </summary>
    public static string? ChromeExecutablePath
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_CHROME_EXE");
            if (!string.IsNullOrWhiteSpace(env))
            {
                var expanded = Environment.ExpandEnvironmentVariables(env.Trim());
                if (File.Exists(expanded))
                    return expanded;
            }

            string[] candidates =
            [
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            ];

            return candidates.FirstOrDefault(File.Exists);
        }
    }

    /// <summary>
    /// Chrome profile directory the tests launch into. A machine with more than one profile opens
    /// the profile picker instead of a browser window, and the tests then attach to the picker.
    /// Override via <c>RW_E2E_CHROME_PROFILE_DIR</c> when the RW extension lives elsewhere than
    /// <c>Default</c>.
    /// </summary>
    public static string ChromeProfileDirectory
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("RW_E2E_CHROME_PROFILE_DIR");
            return string.IsNullOrWhiteSpace(env) ? "Default" : env.Trim();
        }
    }

    /// <summary>
    /// Default timeout for Chrome launch/attach.
    /// Override via <c>RW_E2E_CHROME_LAUNCH_TIMEOUT_SEC</c>.
    /// </summary>
    public const int DefaultChromeLaunchTimeoutSeconds = 30;

    public static TimeSpan ChromeLaunchTimeout => TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RW_E2E_CHROME_LAUNCH_TIMEOUT_SEC"), out var s)
            ? s
            : DefaultChromeLaunchTimeoutSeconds);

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
