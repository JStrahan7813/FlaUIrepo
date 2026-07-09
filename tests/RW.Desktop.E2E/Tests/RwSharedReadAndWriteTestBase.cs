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
/// 1) inject license fixture, 2) launch RW, 3) validate toolbar,
/// 4) close app + remove injected fixture on teardown, 5) attach Allure evidence.
/// </summary>
public abstract class RwSharedReadAndWriteTestBase : RwTestBase
{
    private RwLicenseFixtureSession? _licenseFixtureSession;
    private RwLicenseFixtureSession? _settingsFixtureSession;
    private Application? _readAndWriteApp;

    [SetUp]
    public void SetUpReadAndWritePerTest()
    {
        // ADMIN PROFILE DIAGNOSTICS: Log where files are actually being copied
        TestContext.Progress.WriteLine($"[RW_E2E] TEST CONTEXT: User={Environment.UserName}, Domain={Environment.UserDomainName}");
        TestContext.Progress.WriteLine($"[RW_E2E] TEST APPDATA: {Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}");
        
        var fixturePath = RwConfiguration.ReadAndWriteLicenseFixturePath;
        var targetPath = RwConfiguration.ReadAndWriteUserLicensePath;

        if (string.IsNullOrWhiteSpace(fixturePath) || string.IsNullOrWhiteSpace(targetPath))
        {
            Assert.Ignore(
                "License fixture paths are not configured. Set RW_E2E_LICENSE_FIXTURE_PATH and RW_E2E_RW_USER_LICENSE_PATH.");
        }

        if (!File.Exists(fixturePath))
        {
            Assert.Ignore($"License fixture file was not found: {fixturePath}");
        }

        TestContext.Progress.WriteLine($"[RW_E2E] COPYING LICENSE: Source={fixturePath}");
        TestContext.Progress.WriteLine($"[RW_E2E] COPYING LICENSE: Target={targetPath}");
        
        _licenseFixtureSession = RwLicenseFixtureSession.Inject(fixturePath, targetPath);
        var injectedExists = File.Exists(targetPath);
        TestContext.Progress.WriteLine(
            $"[RW_E2E] License injected. Target exists: {injectedExists}");
        
        if (!injectedExists)
        {
            TestContext.Progress.WriteLine($"[RW_E2E] ERROR: License file not found at target after injection!");
            TestContext.Progress.WriteLine($"[RW_E2E] This may indicate the admin profile has a different APPDATA path.");
            TestContext.Progress.WriteLine($"[RW_E2E] Target directory may not exist or be inaccessible.");
            var targetDir = Path.GetDirectoryName(targetPath);
            if (Directory.Exists(targetDir))
            {
                TestContext.Progress.WriteLine($"[RW_E2E] Target directory EXISTS: {targetDir}");
                var filesInDir = Directory.GetFiles(targetDir, "*.*");
                TestContext.Progress.WriteLine($"[RW_E2E] Files in target directory: {string.Join(", ", filesInDir.Select(Path.GetFileName))}");
            }
            else
            {
                TestContext.Progress.WriteLine($"[RW_E2E] Target directory DOES NOT EXIST: {targetDir}");
            }
        }
        
        // Debug: Log user profile state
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
        
        AttachText("License Fixture Mapping", $"Source: {fixturePath}{Environment.NewLine}Target: {targetPath}");

        var settingsFixturePath = RwConfiguration.ReadAndWriteSettingsFixturePath;
        var settingsTargetPath = RwConfiguration.ReadAndWriteUserSettingsPath;
        if (File.Exists(settingsFixturePath))
        {
            _settingsFixtureSession = RwLicenseFixtureSession.Inject(settingsFixturePath, settingsTargetPath);
            AttachText("Settings Fixture Mapping", $"Source: {settingsFixturePath}{Environment.NewLine}Target: {settingsTargetPath}");
        }

        // Bootstrap license activation before startup so tool windows (for example Dictionary)
        // do not switch to a sign-in flow on clean agents.
        var bootstrappedProductCode = RwLicenseBootstrap.ApplyFromConfiguredFile();
        if (!string.IsNullOrWhiteSpace(bootstrappedProductCode))
        {
            TestContext.Progress.WriteLine(
                $"[RW_E2E] Product code bootstrapped from RW_E2E_RW_LICENSE_FILE: {bootstrappedProductCode}");
        }

        var configuredProductCode = RwConfiguration.ReadAndWriteProductCode;
        if (!string.IsNullOrWhiteSpace(configuredProductCode))
        {
            if (!RwRegistry.TrySetReadAndWrite12ProductCode(configuredProductCode, out var writeError))
            {
                TestContext.Progress.WriteLine(
                    $"[RW_E2E] WARNING: Could not write ProductCode to HKLM registry: {writeError}. "
                    + "Some features (like Dictionary) may require sign-in. Run tests elevated or provide RW_E2E_RW_LICENSE_FILE with a .reg import instead.");
            }
            else
            {
                TestContext.Progress.WriteLine($"[RW_E2E] ProductCode written to registry: {configuredProductCode}");
            }
        }

        // Ensure RW starts with the just-injected state.
        RwProcessLookup.KillIfRunning(RwConfiguration.ReadAndWriteProcessName);
        WaitForPostCleanupStability();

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
    }

    [TearDown]
    public void TearDownReadAndWritePerTest()
    {
        _readAndWriteApp = null;

        _licenseFixtureSession?.Dispose();
        _licenseFixtureSession = null;

        _settingsFixtureSession?.Dispose();
        _settingsFixtureSession = null;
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
