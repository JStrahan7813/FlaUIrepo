using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Owns <see cref="Application"/> instances for Read&amp;Write and target apps.
/// Always bring the target app to a ready state before driving the R&amp;W toolbar.
/// Attached processes are not closed on dispose; launched processes are closed - except in fast
/// mode, where they outlive the test and are closed once at the end of the run.
/// </summary>
public sealed class AppManager : IDisposable
{
    private readonly List<(Application App, bool CloseOnDispose)> _tracked = [];
    private readonly bool _reuseLaunchedApps;
    private bool _disposed;

    public UIA3Automation Automation { get; } = new();

    /// <param name="reuseLaunchedApps">
    /// Attach to the app instances this run already launched instead of starting fresh ones, and
    /// leave them running on dispose. Fast mode only — see <see cref="RwConfiguration.IsFastRunMode"/>.
    /// </param>
    public AppManager(bool reuseLaunchedApps = false)
    {
        _reuseLaunchedApps = reuseLaunchedApps;
    }

    /// <summary>True when this run already owns a running <paramref name="kind"/> to attach to.</summary>
    public bool HasLiveApp(RwAppKind kind) =>
        _reuseLaunchedApps && RwFastSession.TryGetLiveProcessId(kind, out _);

    public Application AttachReadAndWrite()
    {
        var app = Application.Attach(RwConfiguration.ReadAndWriteProcessName + ".exe");
        return Track(app, closeOnDispose: false);
    }

    /// <summary>
    /// Launches Read&amp;Write from <see cref="RwConfiguration.ReadAndWriteExecutablePath"/>.
    /// Throws when no launch path is configured.
    /// </summary>
    /// <remarks>
    /// Uses UseShellExecute + attach-by-name rather than <see cref="Application.Launch"/> because
    /// ReadAndWrite.exe is a launcher stub that spawns the real UI process and then exits.
    /// Application.Launch would track the dead launcher PID, which has no UIA windows.
    /// </remarks>
    public Application LaunchReadAndWrite()
    {
        if (TryAttachReusedApp(RwAppKind.ReadAndWrite, out var reused))
            return reused;

        var path = RwConfiguration.ReadAndWriteExecutablePath;
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException(
                "RW_E2E_RW_EXECUTABLE is not set and default Read&Write executable path was not found.");

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true,
        });

        var app = Retry.WhileNull(
                () => TryAttachRwWithUiaWindows(Automation),
                RwConfiguration.RwLaunchTimeout,
                TimeSpan.FromMilliseconds(500))
            .Result;

        if (app is null)
            throw new InvalidOperationException(
                $"Read&Write process '{RwConfiguration.ReadAndWriteProcessName}' did not expose any UIA-accessible windows within the timeout.");

        return TrackLaunched(app, RwAppKind.ReadAndWrite);
    }

    /// <summary>
    /// Starts Read&amp;Write if <see cref="RwConfiguration.ReadAndWriteExecutablePath"/> is set; otherwise attaches.
    /// </summary>
    public Application LaunchOrAttachReadAndWrite()
    {
        var path = RwConfiguration.ReadAndWriteExecutablePath;
        if (string.IsNullOrWhiteSpace(path))
            return AttachReadAndWrite();

        var app = Application.Launch(path);
        return Track(app, closeOnDispose: true);
    }

    public Application AttachNotepad()
    {
        var app = Application.Attach("notepad.exe");
        return Track(app, closeOnDispose: false);
    }

    /// <summary>
    /// Starts Notepad and attaches once a main window exists.
    /// On Windows 11 the first process can exit after handing off to the app package; <see cref="Application.Launch"/> alone may hold a stale PID.
    /// </summary>
    public Application LaunchNotepad()
    {
        if (TryAttachReusedApp(RwAppKind.Notepad, out var reused))
            return reused;

        var notepadPath = RwConfiguration.NotepadExecutablePath;
        if (string.IsNullOrWhiteSpace(notepadPath))
            throw new InvalidOperationException(
                "Notepad executable was not found. Set RW_E2E_NOTEPAD_EXE to an explicit path on this agent.");

        // Snapshot existing Notepad PIDs before launch so we can distinguish the newly created
        // process from any already-running instance (important on Windows 11 where Notepad can
        // reuse an existing process and the launcher stub exits immediately).
        var existingPids = new HashSet<int>(
            Process.GetProcessesByName("Notepad").Select(p => p.Id));

        var launched = Process.Start(new ProcessStartInfo
        {
            FileName = notepadPath,
            UseShellExecute = true,
        });

        var launchedPid = launched?.Id;

        var app = Retry.WhileNull(
                () => TryAttachNotepadWithMainWindow(launchedPid, existingPids),
                RwConfiguration.NotepadLaunchTimeout,
                TimeSpan.FromMilliseconds(200))
            .Result;

        if (app is null)
            throw new InvalidOperationException(
                $"Notepad did not expose a main window in {RwConfiguration.NotepadLaunchTimeout.TotalSeconds:0}s. " +
                "If this is a cloud agent, verify it has an interactive desktop session and consider increasing RW_E2E_NOTEPAD_LAUNCH_TIMEOUT_SEC.");

        return TrackLaunched(app, RwAppKind.Notepad);
    }

    /// <summary>
    /// Finds the ReadAndWrite process that has UIA-accessible windows and attaches to it.
    /// Tries both desktop enumeration and direct FromHandle access, because some apps
    /// (including R&amp;W) have windows that are reachable via HWND but not via UIA tree enumeration.
    /// </summary>
    private static Application? TryAttachRwWithUiaWindows(UIA3Automation automation)
    {
        Application? best = null;
        int bestWindowCount = 0;

        foreach (var process in Process.GetProcessesByName(RwConfiguration.ReadAndWriteProcessName))
        {
            Application? candidate = null;
            try
            {
                if (process.HasExited)
                    continue;

                candidate = Application.Attach(process.Id);
                var windows = candidate.GetAllTopLevelWindows(automation);

                int effectiveCount = windows.Length;

                // Fallback: some apps don't appear in UIA desktop enumeration but are accessible
                // via FromHandle. If enumeration returns nothing, probe the MainWindowHandle directly.
                if (effectiveCount == 0 && process.MainWindowHandle != IntPtr.Zero)
                {
                    try
                    {
                        var el = automation.FromHandle(process.MainWindowHandle);
                        if (el != null)
                            effectiveCount = 1; // window is UIA-accessible even if not in tree enumeration
                    }
                    catch { /* UIA provider not ready yet; will retry */ }
                }

                NUnit.Framework.TestContext.Progress.WriteLine(
                    $"[RW_E2E] TryAttachRw: PID={process.Id} MWH={process.MainWindowHandle} UiaWindows={windows.Length} Effective={effectiveCount}");

                if (effectiveCount > bestWindowCount)
                {
                    best?.Dispose();
                    best = candidate;
                    bestWindowCount = effectiveCount;
                    candidate = null; // ownership transferred to best
                }
            }
            catch
            {
                // Process may exit between enumeration and attach.
            }
            finally
            {
                candidate?.Dispose();
            }
        }

        return best;
    }

    private static Application? TryAttachNotepadWithMainWindow(int? launchedPid, HashSet<int>? existingPids = null)
    {
        // First preference: the directly launched PID is still alive with a window.
        if (launchedPid is int pid)
        {
            try
            {
                var launchedProcess = Process.GetProcessById(pid);
                if (!launchedProcess.HasExited && launchedProcess.MainWindowHandle != IntPtr.Zero)
                    return Application.Attach(launchedProcess.Id);
            }
            catch
            {
                // Launcher can exit after handoff; fall back to process-name attach.
            }
        }

        // Second preference: a NEW Notepad process (not in the pre-launch snapshot) with a main window.
        // This handles Windows 11 where the launcher stub exits and a fresh process is created.
        if (existingPids is not null)
        {
            foreach (var process in Process.GetProcessesByName("Notepad"))
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                        continue;
                    if (existingPids.Contains(process.Id))
                        continue;

                    return Application.Attach(process.Id);
                }
                catch
                {
                    // Process may exit between enumeration and attach.
                }
            }
        }

        // Last resort: any Notepad process with a main window. Used when no snapshot was taken,
        // or when Windows 11 added a tab to an already-running process (same PID, new window).
        foreach (var process in Process.GetProcessesByName("Notepad"))
        {
            try
            {
                if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                    continue;

                return Application.Attach(process.Id);
            }
            catch
            {
                // Process may exit between enumeration and attach.
            }
        }

        return null;
    }

    /// <summary>
    /// Launches Microsoft Word and attaches once a main window is available.
    /// </summary>
    public Application LaunchWord()
    {
        if (TryAttachReusedApp(RwAppKind.Word, out var reused))
        {
            // Every test in a fast-mode run gets the same Word, so hand it the blank document a
            // fresh launch would have opened - typed text and highlight formatting must not carry over.
            WordComInterop.TryStartBlankDocument();
            return reused;
        }

        var wordPath = RwConfiguration.WordExecutablePath;
        if (string.IsNullOrWhiteSpace(wordPath))
            throw new InvalidOperationException(
                "Word executable was not found. Set RW_E2E_WORD_EXE to an explicit path on this agent.");

        var existingPids = new HashSet<int>(
            Process.GetProcessesByName("WINWORD").Select(p => p.Id));

        // /w opens a new blank document directly, bypassing the Word Start Screen.
        var launched = Process.Start(new ProcessStartInfo
        {
            FileName = wordPath,
            Arguments = "/w",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Maximized,
        });

        var launchedPid = launched?.Id;

        var app = Retry.WhileNull(
                () => TryAttachWordWithMainWindow(launchedPid, existingPids),
                RwConfiguration.WordLaunchTimeout,
                TimeSpan.FromMilliseconds(500))
            .Result;

        if (app is null)
            throw new InvalidOperationException(
                $"Word did not expose a main window in {RwConfiguration.WordLaunchTimeout.TotalSeconds:0}s. " +
                "Verify Word is installed and the agent has an interactive desktop session.");

        return TrackLaunched(app, RwAppKind.Word);
    }

    public Application AttachWord()
    {
        var app = Application.Attach("WINWORD.EXE");
        return Track(app, closeOnDispose: false);
    }

    private static Application? TryAttachWordWithMainWindow(int? launchedPid, HashSet<int>? existingPids = null)
    {
        if (launchedPid is int pid)
        {
            try
            {
                var launchedProcess = Process.GetProcessById(pid);
                if (!launchedProcess.HasExited && launchedProcess.MainWindowHandle != IntPtr.Zero)
                    return Application.Attach(launchedProcess.Id);
            }
            catch
            {
                // Launcher may exit after handing off; fall through.
            }
        }

        if (existingPids is not null)
        {
            foreach (var process in Process.GetProcessesByName("WINWORD"))
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                        continue;
                    if (existingPids.Contains(process.Id))
                        continue;

                    return Application.Attach(process.Id);
                }
                catch
                {
                    // Process may exit between enumeration and attach.
                }
            }
        }

        foreach (var process in Process.GetProcessesByName("WINWORD"))
        {
            try
            {
                if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                    continue;

                return Application.Attach(process.Id);
            }
            catch
            {
                // Process may exit between enumeration and attach.
            }
        }

        return null;
    }

    /// <summary>
    /// Starts Google Chrome and attaches once the browser window is available.
    /// Chrome must already have the Read&amp;Write Desktop Support extension
    /// (id: ofdopmlmgifpfkijadehmhjccbefaeec) installed in the default user profile.
    /// </summary>
    public Application LaunchChrome()
    {
        if (TryAttachReusedApp(RwAppKind.Chrome, out var reused))
        {
            CloseChromeRestoreDialog(reused);
            return reused;
        }

        var chromePath = RwConfiguration.ChromeExecutablePath;
        if (string.IsNullOrWhiteSpace(chromePath))
            throw new InvalidOperationException(
                "Chrome executable was not found. Set RW_E2E_CHROME_EXE to an explicit path on this agent.");

        var existingPids = new HashSet<int>(
            Process.GetProcessesByName("chrome").Select(p => p.Id));

        Process.Start(new ProcessStartInfo
        {
            FileName = chromePath,
            // --force-renderer-accessibility: the renderer exposes a full UIA tree for web content.
            // --profile-directory: a machine with several profiles otherwise opens the profile
            // picker, and the tests attach to that instead of a browser window.
            // The rest suppress interstitials (first-run setup, "Sign in to Chrome", default
            // browser nag, crash-restore bubble) that otherwise steal focus from the omnibox
            // after the previous Chrome instance was force-killed between test runs.
            Arguments = "--force-renderer-accessibility "
                        + $"--profile-directory=\"{RwConfiguration.ChromeProfileDirectory}\" "
                        + "--no-first-run --no-default-browser-check "
                        + "--disable-session-crashed-bubble --disable-sync",
            UseShellExecute = true,
        });

        var app = Retry.WhileNull(
                () => TryAttachChromeWithMainWindow(existingPids),
                RwConfiguration.ChromeLaunchTimeout,
                TimeSpan.FromMilliseconds(500))
            .Result;

        if (app is null)
            throw new InvalidOperationException(
                $"Chrome did not expose a browser window in {RwConfiguration.ChromeLaunchTimeout.TotalSeconds:0}s. " +
                "Verify Chrome is installed and the agent has an interactive desktop session.");

        TrackLaunched(app, RwAppKind.Chrome);
        CloseChromeRestoreDialog(app);
        return app;
    }

    private void CloseChromeRestoreDialog(Application app)
    {
        var dialogs = Retry.WhileNull(() =>
        {
            var found = FindChromeRestoreDialogs(app);
            return found.Length > 0 ? found : null;
        }, TimeSpan.FromSeconds(2), RwConfiguration.ShortUiPoll).Result;
        if (dialogs is null)
            return;

        Evidence.Step("Close Chrome restore alert", () =>
        {
            foreach (var dialog in dialogs)
            {
                var frame = dialog.FindFirstDescendant(cf => cf.ByClassName("BubbleFrameView"));
                var close = frame?.FindFirstChild(cf =>
                    cf.ByControlType(ControlType.Button).And(cf.ByClassName("ImageButton")))
                    ?? throw new InvalidOperationException("Chrome Restore pages dialog was found, but its Close button was not.");
                close.AsButton().Click();
            }

            var dismissed = Retry.WhileFalse(
                () => FindChromeRestoreDialogs(app).Length == 0,
                TimeSpan.FromSeconds(2),
                RwConfiguration.ShortUiPoll).Result;

            if (!dismissed)
            {
                FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
                dismissed = Retry.WhileFalse(
                    () => FindChromeRestoreDialogs(app).Length == 0,
                    TimeSpan.FromSeconds(2),
                    RwConfiguration.ShortUiPoll).Result;
            }

            if (!dismissed)
                throw new InvalidOperationException(
                    "Chrome Restore pages dialog remained open after clicking Close and pressing Escape.");
        });
    }

    private AutomationElement[] FindChromeRestoreDialogs(Application app) =>
        app.GetAllTopLevelWindows(Automation)
            .SelectMany(window => window.FindAllDescendants(cf => cf.ByClassName("RootView")))
            .Where(element => element.Properties.AriaRole.ValueOrDefault == "alert"
                && element.FindFirstDescendant(cf => cf.ByClassName("BubbleDialogModelHostContentsView")) is not null)
            .ToArray();

    private static Application? TryAttachChromeWithMainWindow(HashSet<int>? existingPids = null)
    {
        // Chrome spawns many child processes (GPU, renderer, network, etc.).
        // Prefer a NEW process (not in pre-launch snapshot) that owns a visible top-level window.
        if (existingPids is not null)
        {
            foreach (var process in Process.GetProcessesByName("chrome"))
            {
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                        continue;
                    if (existingPids.Contains(process.Id))
                        continue;

                    return Application.Attach(process.Id);
                }
                catch
                {
                    // Process may exit between enumeration and attach.
                }
            }
        }

        // Fallback: any chrome process with a main window.
        foreach (var process in Process.GetProcessesByName("chrome"))
        {
            try
            {
                if (process.MainWindowHandle == IntPtr.Zero || process.HasExited)
                    continue;

                return Application.Attach(process.Id);
            }
            catch
            {
                // Process may exit between enumeration and attach.
            }
        }

        return null;
    }

    public Application AttachChrome()
    {
        var app = Application.Attach("chrome.exe");
        return Track(app, closeOnDispose: false);
    }

    /// <summary>
    /// Launches Chrome and attaches to its main window, or attaches to an already-running
    /// Chrome process if one exists. Used by fixture-level setup so the browser survives
    /// across tests in the same fixture.
    /// </summary>
    public Application LaunchOrAttachChrome()
    {
        var existing = Process.GetProcessesByName("chrome")
            .FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero && !p.HasExited);

        if (existing is not null)
        {
            try
            {
                var app = Application.Attach(existing.Id);
                return Track(app, closeOnDispose: true);
            }
            catch
            {
                // Fall through to launch.
            }
        }

        return LaunchChrome();
    }

    public Application AttachEdge()
    {
        var app = Application.Attach("msedge.exe");
        return Track(app, closeOnDispose: false);
    }

    private Application Track(Application app, bool closeOnDispose)
    {
        _tracked.Add((app, closeOnDispose));
        return app;
    }

    /// <summary>
    /// Attaches to the instance an earlier test in this run launched. Never closed on dispose —
    /// the run owns it until <see cref="RwFastSession.CloseAll"/>.
    /// </summary>
    private bool TryAttachReusedApp(RwAppKind kind, [NotNullWhen(true)] out Application? app)
    {
        app = null;

        if (!_reuseLaunchedApps || !RwFastSession.TryGetLiveProcessId(kind, out var processId))
            return false;

        try
        {
            app = Track(Application.Attach(processId), closeOnDispose: false);
            return true;
        }
        catch
        {
            // Process died between the liveness check and the attach; launch a new one instead.
            return false;
        }
    }

    /// <summary>Tracks a freshly launched app, keeping it open for later tests in a fast-mode run.</summary>
    private Application TrackLaunched(Application app, RwAppKind kind)
    {
        if (!_reuseLaunchedApps)
            return Track(app, closeOnDispose: true);

        RwFastSession.Remember(kind, app.ProcessId);
        return Track(app, closeOnDispose: false);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        for (var i = _tracked.Count - 1; i >= 0; i--)
        {
            var (app, closeOnDispose) = _tracked[i];
            try
            {
                if (closeOnDispose)
                {
                    app.Close();

                    try
                    {
                        Retry.WhileFalse(
                            () => app.HasExited,
                            TimeSpan.FromSeconds(5),
                            TimeSpan.FromMilliseconds(200));
                    }
                    catch
                    {
                        // Best-effort wait only.
                    }

                    if (!app.HasExited)
                    {
                        try
                        {
                            app.Kill();
                        }
                        catch
                        {
                            // Ignore.
                        }
                    }
                }
            }
            catch
            {
                // Best-effort teardown for test isolation.
            }

            try
            {
                app.Dispose();
            }
            catch
            {
                // Ignore.
            }
        }

        _tracked.Clear();
        Automation.Dispose();
    }
}
