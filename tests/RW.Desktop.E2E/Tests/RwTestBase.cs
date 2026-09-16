using System.Diagnostics;
using Allure.NUnit;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.Tests;

/// <summary>
/// STA is required for reliable UI Automation on Windows.
/// </summary>
[TestFixture]
[AllureNUnit]
[Apartment(System.Threading.ApartmentState.STA)]
public abstract class RwTestBase
{
    protected AppManager Apps { get; private set; } = null!;

    [SetUp]
    public void SetUpApps()
    {
        // Fast mode still gets its own manager and automation per test; what it reuses is the
        // running app processes, which RwTestRunLifecycle closes at the end of the run.
        Apps = new AppManager(reuseLaunchedApps: RwConfiguration.IsFastRunMode);
    }

    [TearDown]
    public void TearDownApps()
    {
        Apps?.Dispose();
    }

    /// <summary>
    /// Kills Word left behind by an earlier run — a stale window makes RW attach to the wrong one
    /// and fail toolbar detection. Does nothing once this run owns a Word to reuse.
    /// </summary>
    protected void EnsureNoStaleWord()
    {
        if (Apps.HasLiveApp(RwAppKind.Word))
            return;

        RwProcessLookup.KillIfRunning("WINWORD");
    }

    /// <summary>
    /// Kills Chrome left behind by an earlier run. Does nothing once this run owns one to reuse.
    /// </summary>
    protected void EnsureNoStaleChrome()
    {
        if (Apps.HasLiveApp(RwAppKind.Chrome))
            return;

        // Graceful close first so the extension can tear down its Native Messaging channel cleanly.
        foreach (var process in Process.GetProcessesByName("chrome"))
        {
            try { process.CloseMainWindow(); } catch { /* best-effort */ }
        }
        Thread.Sleep(3000);

        RwProcessLookup.KillIfRunning("chrome");
        Thread.Sleep(2000);
    }
}
