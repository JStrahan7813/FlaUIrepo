using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Owns <see cref="Application"/> instances for Read&amp;Write and target apps.
/// Always bring the target app to a ready state before driving the R&amp;W toolbar.
/// Attached processes are not closed on dispose; launched processes are closed.
/// </summary>
public sealed class AppManager : IDisposable 
{
    private readonly List<(Application App, bool CloseOnDispose)> _tracked = [];
    private bool _disposed;  

    public UIA3Automation Automation { get; } = new();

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

        return Track(app, closeOnDispose: true);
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
        Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "notepad.exe"),
            UseShellExecute = true,
        });

        var app = Retry.WhileNull(
                () => TryAttachNotepadWithMainWindow(),
                TimeSpan.FromSeconds(45),
                TimeSpan.FromMilliseconds(200))
            .Result;

        if (app is null)
            throw new InvalidOperationException("Notepad did not expose a main window in time.");

        return Track(app, closeOnDispose: true);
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

    private static Application? TryAttachNotepadWithMainWindow()
    {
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

    public Application AttachWord()
    {
        var app = Application.Attach("WINWORD.EXE");
        return Track(app, closeOnDispose: false);
    }

    public Application AttachChrome()
    {
        var app = Application.Attach("chrome.exe");
        return Track(app, closeOnDispose: false);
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
