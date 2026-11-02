using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Tests that exercise Read&amp;Write functionality in combination with Google Chrome.
/// Prerequisites on the test machine:
/// <list type="bullet">
///   <item>Chrome installed with the 'Support for Read&amp;Write Desktop™' extension
///         (id: ofdopmlmgifpfkijadehmhjccbefaeec) active in the default user profile.</item>
///   <item>Read&amp;Write Windows installed (or available via RW_E2E_RW_EXECUTABLE),
///         with a valid licence so the toolbar features are unlocked.</item>
/// </list>
/// Read&amp;Write is launched and validated per-test via <see cref="RwSharedReadAndWriteTestBase"/>.
/// </summary>
public sealed class ChromeWithReadWriteTests : RwSharedReadAndWriteTestBase
{
    private const string TargetUrl = "https://www.qaheroes.com/web/";
    private const string ExpectedHeadingText = "Responsive Test Site";

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        EnsureNoStaleChrome();
    }

    [Test]
    public async Task Chrome_SelectAll_Highlight_AppearsYellow()
    {
        TestContext.WriteLine("Launching Google Chrome...");
        var chromeApp = Apps.LaunchChrome();

        TestContext.WriteLine("Waiting for Chrome main window...");
        var chromeWindow = chromeApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException(
                "Chrome main window not found within the timeout. " +
                "Ensure Chrome is installed and the agent has an interactive desktop session.");

        TestContext.WriteLine($"Chrome window ready: '{chromeWindow.Title}'");
        var browser = new ChromeBrowser(chromeWindow);

        // Give the RW Desktop Support extension time to establish its Native Messaging connection to RW.
        TestContext.WriteLine("Waiting for RW extension to connect to RW app...");
        System.Threading.Thread.Sleep(5000);

        TestContext.WriteLine($"Navigating to '{TargetUrl}' and waiting for heading...");
        browser.NavigateAndWaitFor(TargetUrl, ExpectedHeadingText, TimeSpan.FromSeconds(30));

        // Reload forces the extension to re-inject its content scripts into the page.
        TestContext.WriteLine("Reloading page to ensure RW extension content scripts are active...");
        var heading = browser.ReloadAndWaitFor(ExpectedHeadingText, TimeSpan.FromSeconds(30))
            ?? throw new InvalidOperationException(
                $"Heading '{ExpectedHeadingText}' was not found after reload. "
                + "Check that the page loaded successfully and the RW Desktop Support extension is active in Chrome.");

        TestContext.WriteLine($"Page loaded — heading found: '{heading.Name}'");

        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();
        var highlightInvoke = toolbar.TryGetHighlightButton()?.Patterns.Invoke.PatternOrDefault
            ?? throw new InvalidOperationException("Highlight button must support UIA Invoke to preserve Chrome focus.");

        TestContext.WriteLine("Selecting heading text for highlighting...");
        browser.FocusPage();
        browser.ClickAndSelectLine(heading);
        Thread.Sleep(TimeSpan.FromSeconds(1));

        TestContext.WriteLine("Clicking Highlight button on the Read&Write toolbar...");
        highlightInvoke.Invoke();

        // Give the RW Desktop Support extension time to inject the highlight into the DOM.
        System.Threading.Thread.Sleep(10000);

        // AiEyes.CheckAsync skips gracefully (Assert.Ignore) when no OpenAI API key is configured.
        TestContext.WriteLine("Capturing Chrome window and verifying yellow highlight via AI vision...");
        await AiEyes.CheckAsync(
            chromeWindow,
            "Is any text on this web page highlighted with a yellow background colour? Answer Yes or No only.",
            "Yes",
            "chrome_rw_highlight_test.png",
            0,
            "high");

        TestContext.WriteLine("Highlight verified — AI vision confirmed yellow highlight is present.");
    }

    [Test]
    public async Task Chrome_SelectAllContent_Highlight_AppearsYellow()
    {
        TestContext.WriteLine("Launching Google Chrome...");
        var chromeApp = Apps.LaunchChrome();

        TestContext.WriteLine("Waiting for Chrome main window...");
        var chromeWindow = chromeApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException(
                "Chrome main window not found within the timeout. " +
                "Ensure Chrome is installed and the agent has an interactive desktop session.");

        TestContext.WriteLine($"Chrome window ready: '{chromeWindow.Title}'");
        var browser = new ChromeBrowser(chromeWindow);

        // Give the RW Desktop Support extension time to establish its Native Messaging connection to RW.
        TestContext.WriteLine("Waiting for RW extension to connect to RW app...");
        System.Threading.Thread.Sleep(5000);

        TestContext.WriteLine($"Navigating to '{TargetUrl}' and waiting for page to load...");
        browser.NavigateAndWaitFor(TargetUrl, ExpectedHeadingText, TimeSpan.FromSeconds(30));

        // Reload forces the extension to re-inject its content scripts into the page.
        TestContext.WriteLine("Reloading page to ensure RW extension content scripts are active...");
        browser.ReloadAndWaitFor(ExpectedHeadingText, TimeSpan.FromSeconds(30));

        // Resolve and expand the toolbar before selecting: window resolution foregrounds Read&Write.
        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();
        Assert.That(toolbar.TryGetHighlightButton(), Is.Not.Null, "Highlight Yellow button not found.");

        TestContext.WriteLine("Selecting all page content for highlighting...");
        browser.ClickContentArea();
        System.Threading.Thread.Sleep(300);
        browser.SelectAllContent();
        System.Threading.Thread.Sleep(300);

        TestContext.WriteLine("Clicking Highlight button on the Read&Write toolbar...");
        toolbar.ClickHighlight();

        // Give the RW Desktop Support extension time to inject highlights across the full page DOM.
        System.Threading.Thread.Sleep(10000);

        // AiEyes.CheckAsync skips gracefully (Assert.Ignore) when no OpenAI API key is configured.
        TestContext.WriteLine("Capturing Chrome window and verifying yellow highlight via AI vision...");
        await AiEyes.CheckAsync(
            chromeWindow,
            "Is any text on this web page highlighted with a yellow background colour? Answer Yes or No only.",
            "Yes",
            "chrome_rw_highlight_all_test.png",
            0,
            "high");

        TestContext.WriteLine("Highlight verified — AI vision confirmed yellow highlight is present.");
    }
}
