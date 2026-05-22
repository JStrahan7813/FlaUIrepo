using FlaUI.Core;
using FlaUI.UIA3;
using NUnit.Framework;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Single Read&amp;Write <see cref="Application"/> for a test fixture: <see cref="Initialize"/> once in
/// <c>[OneTimeSetUp]</c>, <see cref="Dispose"/> in <c>[OneTimeTearDown]</c>. Each test still gets its own
/// <see cref="AppManager"/> (and <see cref="UIA3Automation"/>); use that automation with <see cref="App"/>.
/// </summary>
public static class RwSharedReadAndWriteSession
{
    private static Application? _app;
    private static bool _closeOnDispose;

    public static Application App =>
        _app ?? throw new InvalidOperationException(
            "Read&Write was not initialized. Ensure [OneTimeSetUp] ran successfully.");

    /// <summary>
    /// Launches or attaches Read&amp;Write and waits until the toolbar is ready (same as a per-test launch).
    /// </summary>
    public static void Initialize()
    {
        var productCode = RwConfiguration.ReadAndWriteProductCode;
        if (!string.IsNullOrWhiteSpace(productCode)
            && !RwRegistry.TrySetReadAndWrite12ProductCode(productCode, out var writeError))
        {
            throw new InvalidOperationException(
                "RW_E2E_RW_PRODUCT_CODE is set but writing HKLM\\SOFTWARE\\WOW6432Node\\Texthelp\\ReadAndWrite12\\ProductCode failed. "
                + writeError);
        }

        if (!RwProcessLookup.IsRunning(RwConfiguration.ReadAndWriteProcessName)
            && string.IsNullOrWhiteSpace(RwConfiguration.ReadAndWriteExecutablePath))
        {
            Assert.Ignore(
                "Read&Write is not running and no launch path is available. Install under the default folder, set RW_E2E_RW_EXECUTABLE, or start Read&Write manually.");
        }

        if (_app is not null)
            return;

        var path = RwConfiguration.ReadAndWriteExecutablePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            _app = Application.Attach(RwConfiguration.ReadAndWriteProcessName + ".exe");
            _closeOnDispose = false;
        }
        else
        {
            _app = Application.Launch(path);
            _closeOnDispose = true;
        }

        using var automation = new UIA3Automation();
        var window = RwWindowResolver.GetInteractiveWindow(_app, automation, RwConfiguration.DefaultUiTimeout);
        var toolbar = new ReadWriteToolbar(window);
        Assert.That(toolbar.WaitUntilVisible(), Is.True);
    }

    public static void Dispose()
    {
        if (_app is null)
            return;

        try
        {
            if (_closeOnDispose)
                _app.Close();
        }
        catch
        {
            // Best-effort.
        }

        try
        {
            _app.Dispose();
        }
        catch
        {
            // Ignore.
        }

        _app = null;
        _closeOnDispose = false;
    }
}
