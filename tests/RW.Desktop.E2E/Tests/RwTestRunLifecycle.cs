using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.Tests;

/// <summary>
/// Closes the apps a fast-mode run keeps open between tests. Normal-mode tests close their own apps
/// on teardown, so there is nothing left for this to do there.
/// </summary>
[SetUpFixture]
public sealed class RwTestRunLifecycle
{
    [OneTimeTearDown]
    public void CloseAppsKeptOpenByFastMode()
    {
        try
        {
            RwFastSession.CloseAll();
        }
        catch (Exception ex)
        {
            // The pipeline cleans up between groups regardless; never fail a run on teardown.
            TestContext.Progress.WriteLine($"[RW_E2E] Fast-mode app teardown failed: {ex.Message}");
        }
    }
}
