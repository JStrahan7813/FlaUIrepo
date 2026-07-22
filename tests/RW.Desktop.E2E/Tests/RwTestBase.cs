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
        Apps = new AppManager();
    }

    [TearDown]
    public void TearDownApps()
    {
        Apps?.Dispose();
    }
}
