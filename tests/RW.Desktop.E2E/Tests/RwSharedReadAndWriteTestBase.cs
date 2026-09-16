using Allure.Net.Commons;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.Internal;
using System.Drawing.Imaging;

namespace RW.Desktop.E2E.Tests;

/// <summary>
/// Per-test Read&amp;Write lifecycle:
/// 1) launch RW with the licence and settings already placed in AppData by copy-locale-profile-to-appdata.ps1,
/// 2) validate toolbar, 3) close app on teardown, 4) attach Allure evidence.
/// In fast mode (<see cref="RwConfiguration.IsFastRunMode"/>) step 1 happens once for the run and step 3 only closes the
/// windows the test opened, leaving the toolbar up for the next test.
/// </summary>
public abstract class RwSharedReadAndWriteTestBase : RwTestBase
{
    private Application? _readAndWriteApp;
    private IntPtr _toolbarWindowHandle;

    [SetUp]
    public void SetUpReadAndWritePerTest()
    {
        TestContext.Progress.WriteLine($"[RW_E2E] TEST CONTEXT: User={Environment.UserName}, Domain={Environment.UserDomainName}");
        TestContext.Progress.WriteLine($"[RW_E2E] TEST APPDATA: {Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}");

        // Log user profile state (licence and settings placed here by copy-locale-profile-to-appdata.ps1)
        var userProfilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Texthelp", "ReadAndWrite", "12");
        if (Directory.Exists(userProfilePath))
        {
            TestContext.Progress.WriteLine($"[RW_E2E] Profile directory: {userProfilePath}");
            var files = Directory.GetFiles(userProfilePath);
            TestContext.Progress.WriteLine($"[RW_E2E] Files in profile: {string.Join(", ", files.Select(f => Path.GetFileName(f)))}");
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                TestContext.Progress.WriteLine($"[RW_E2E]   {Path.GetFileName(file)} ({info.Length} bytes)");
            }
        }
        else
        {
            TestContext.Progress.WriteLine($"[RW_E2E] Profile directory does not exist: {userProfilePath}");
        }
        
        // Ensure RW is not already running before the test launches it fresh. A fast-mode run
        // launches RW once and keeps it, so only the test that starts it pays this.
        if (!Apps.HasLiveApp(RwAppKind.ReadAndWrite))
        {
            RwProcessLookup.KillIfRunning(RwConfiguration.ReadAndWriteProcessName);
            WaitForPostCleanupStability();
        }

        if (string.IsNullOrWhiteSpace(RwConfiguration.ReadAndWriteExecutablePath))
        {
            Assert.Ignore(
                "RW_E2E_RW_EXECUTABLE is not set and default Read&Write executable path was not found.");
        }

        _readAndWriteApp = Apps.LaunchReadAndWrite();

        var window = RwWindowResolver.GetInteractiveWindow(_readAndWriteApp, Apps.Automation, RwConfiguration.DefaultUiTimeout);
        var toolbar = new ReadWriteToolbar(window);
        var toolbarVisible = toolbar.WaitUntilVisible();
        string windowTitle;
        string windowBounds;
        try { windowTitle = window.Title; } catch { windowTitle = "<unavailable>"; }
        try { windowBounds = window.BoundingRectangle.ToString(); } catch { windowBounds = "<unavailable>"; }
        TestContext.Progress.WriteLine(
            $"[RW_E2E] Toolbar wait result={toolbarVisible} WindowTitle='{windowTitle}' Bounds={windowBounds}");
        
        // ADMIN PROFILE DIAGNOSTICS: Check R&W process environment to see if it has different APPDATA
        try
        {
            var rwProcessId = _readAndWriteApp.ProcessId;
            var rwProcess = System.Diagnostics.Process.GetProcessById(rwProcessId);
            TestContext.Progress.WriteLine($"[RW_E2E] R&W PROCESS: ID={rwProcessId}, Name={rwProcess.ProcessName}");
            
            // Try to read environment from R&W process (may not work on all systems)
            // Alternative: check if license file exists in both test context and what R&W might see
            var licensePath = RwConfiguration.ReadAndWriteUserLicensePath;
            var licenseExists = File.Exists(licensePath);
            TestContext.Progress.WriteLine($"[RW_E2E] R&W ENVIRONMENT: License file visible at {licensePath}? {licenseExists}");
            
            // If license doesn't exist, try to determine where R&W actually looks
            if (!licenseExists)
            {
                // Check if file is in test user's profile but not visible to R&W process
                var testAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var rwLicenseDir = Path.Combine(testAppData, "Texthelp", "ReadAndWrite", "12");
                if (Directory.Exists(rwLicenseDir))
                {
                    TestContext.Progress.WriteLine($"[RW_E2E] WARNING: License directory exists but file missing: {rwLicenseDir}");
                    var allFiles = Directory.GetFiles(rwLicenseDir, "*.*");
                    TestContext.Progress.WriteLine($"[RW_E2E] Files in directory: {string.Join(", ", allFiles.Select(Path.GetFileName))}");
                }
            }
        }
        catch (Exception ex)
        {
            TestContext.Progress.WriteLine($"[RW_E2E] R&W environment diagnostics failed: {ex.Message}");
        }
        
        // Debug: Check R&W version and profile state after launch
        try
        {
            var rwExe = RwConfiguration.ReadAndWriteExecutablePath;
            if (File.Exists(rwExe))
            {
                var versionInfo = System.Diagnostics.FileVersionInfo.GetVersionInfo(rwExe);
                TestContext.Progress.WriteLine($"[RW_E2E] DEBUG: R&W version: {versionInfo.FileVersion}");
            }
        }
        catch (Exception ex)
        {
            TestContext.Progress.WriteLine($"[RW_E2E] DEBUG: Could not read R&W version: {ex.Message}");
        }
        
        // Debug: Check profile state after R&W launched
        if (Directory.Exists(userProfilePath))
        {
            var files = Directory.GetFiles(userProfilePath);
            TestContext.Progress.WriteLine($"[RW_E2E] DEBUG: Profile after R&W launch - Files: {string.Join(", ", files.Select(f => Path.GetFileName(f)))}");
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                TestContext.Progress.WriteLine($"[RW_E2E] DEBUG:   {Path.GetFileName(file)} ({info.Length} bytes, modified {info.LastWriteTime})");
            }
        }
        
        Assert.That(toolbarVisible, Is.True, "Read&Write toolbar did not become visible.");

        var dictionaryButtonReady = toolbar.TryGetDictionaryButton(TimeSpan.FromSeconds(2)) is not null;
        TestContext.Progress.WriteLine($"[RW_E2E] Dictionary button visible={dictionaryButtonReady}");

        AttachWindowScreenshot(window, "Read&Write Toolbar State");
        _toolbarWindowHandle = TryGetNativeHandle(window);
    }

    [TearDown]
    public void TearDownReadAndWritePerTest()
    {
        // Fast mode leaves RW running, so a dialog this test opened - the Dictionary panel, say -
        // would still be on screen, and window resolution picks the largest window, not the toolbar.
        if (RwConfiguration.IsFastRunMode)
            CloseWindowsOtherThanToolbar();

        _readAndWriteApp = null;
    }

    /// <summary>
    /// Closes the Read&amp;Write dialogs a test opened. Only windows with real bounds, and never the
    /// toolbar resolved at setup: a zero-area background window can be the one holding RW open.
    /// </summary>
    private void CloseWindowsOtherThanToolbar()
    {
        if (_readAndWriteApp is null || _toolbarWindowHandle == IntPtr.Zero)
            return;

        try
        {
            foreach (var window in _readAndWriteApp.GetAllTopLevelWindows(Apps.Automation))
            {
                if (TryGetNativeHandle(window) == _toolbarWindowHandle || !HasVisibleBounds(window))
                    continue;

                TestContext.Progress.WriteLine($"[RW_E2E] Closing leftover Read&Write window '{TryGetName(window)}'.");
                try { window.Close(); } catch { /* best-effort */ }
            }
        }
        catch (Exception ex)
        {
            TestContext.Progress.WriteLine($"[RW_E2E] Could not close extra Read&Write windows: {ex.Message}");
        }
    }

    private static IntPtr TryGetNativeHandle(AutomationElement element)
    {
        try { return element.FrameworkAutomationElement.NativeWindowHandle; }
        catch { return IntPtr.Zero; }
    }

    private static bool HasVisibleBounds(AutomationElement element)
    {
        try
        {
            var bounds = element.BoundingRectangle;
            return bounds.Width * bounds.Height > 100;
        }
        catch
        {
            return false;
        }
    }

    private static string TryGetName(AutomationElement element)
    {
        try { return element.Name; }
        catch { return "<unavailable>"; }
    }

    /// <summary>Read&amp;Write process launched for the current test.</summary>
    protected Application SharedReadAndWriteApp =>
        _readAndWriteApp ?? throw new InvalidOperationException("Read&Write app was not initialized for this test.");

    /// <summary>Resolve the main R&amp;W window using this test run's <see cref="RwTestBase.Apps"/> automation.</summary>
    protected Window GetReadAndWriteWindow() =>
        RwWindowResolver.GetInteractiveWindow(SharedReadAndWriteApp, Apps.Automation, RwConfiguration.DefaultUiTimeout);

    /// <summary>Toolbar on the shared R&amp;W window (re-waits for visibility with the current automation).</summary>
    protected ReadWriteToolbar GetReadAndWriteToolbar()
    {
        var window = GetReadAndWriteWindow();
        var toolbar = new ReadWriteToolbar(window);
        Assert.That(toolbar.WaitUntilVisible(), Is.True);
        return toolbar;
    }

    private static void AttachText(string name, string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"rw-e2e-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, content);
        TryAddAttachment(name, "text/plain", path);
    }

    private static void AttachWindowScreenshot(Window window, string name)
    {
        try
        {
            using var bitmap = window.Capture();
            var path = Path.Combine(Path.GetTempPath(), $"rw-e2e-{Guid.NewGuid():N}.png");
            bitmap.Save(path, ImageFormat.Png);
            TryAddAttachment(name, "image/png", path);
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[RW_E2E] Screenshot capture failed for '{name}': {ex.Message}");
        }
    }

    private static void TryAddAttachment(string name, string mimeType, string path)
    {
        try
        {
            AllureApi.AddAttachment(name, mimeType, path);
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[Allure] Could not add attachment '{name}': {ex.Message}");
        }
    }

    private static void WaitForPostCleanupStability()
    {
        var settleWindow = RwConfiguration.PostCleanupSettleWindow;
        var maxWait = RwConfiguration.PostCleanupSettleTimeout;
        var deadline = DateTime.UtcNow + maxWait;
        DateTime? cleanSince = null;

        TestContext.Progress.WriteLine(
            $"[RW_E2E] Waiting for post-cleanup stability (settle={settleWindow.TotalSeconds}s, timeout={maxWait.TotalSeconds}s)");

        while (DateTime.UtcNow < deadline)
        {
            var rwRunning = RwProcessLookup.IsRunning(RwConfiguration.ReadAndWriteProcessName);
            var notepadRunning = RwProcessLookup.IsRunning("Notepad");

            if (!rwRunning && !notepadRunning)
            {
                cleanSince ??= DateTime.UtcNow;
                var cleanDuration = DateTime.UtcNow - cleanSince.Value;
                if (cleanDuration >= settleWindow)
                {
                    TestContext.Progress.WriteLine(
                        $"[RW_E2E] Post-cleanup stability reached after {cleanDuration.TotalSeconds:F1}s.");
                    return;
                }
            }
            else
            {
                cleanSince = null;
            }

            Thread.Sleep(RwConfiguration.ShortUiPoll);
        }

        TestContext.Progress.WriteLine(
            "[RW_E2E] Post-cleanup stability wait timed out; continuing launch with best effort.");
    }

}
