using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Exercises the Read&amp;Write Check It tool against misspelled text typed into a Chrome web
/// page: Check It flags the misspelling, the test accepts its suggested correction, and the
/// corrected word is asserted back in the page.
/// </summary>
/// <remarks>
/// Prerequisites on the test machine, same as the other Chrome + Read&amp;Write tests:
/// <list type="bullet">
///   <item>Chrome installed with the 'Support for Read&amp;Write Desktop™' extension
///         (id: ofdopmlmgifpfkijadehmhjccbefaeec) active in the default user profile.</item>
///   <item>Read&amp;Write Windows installed (or available via RW_E2E_RW_EXECUTABLE),
///         with a valid licence and Check It enabled in the staged settings profile.</item>
/// </list>
/// </remarks>
public sealed class ChromeCheckItTests : RwSharedReadAndWriteTestBase
{
    /// <summary>
    /// Deliberately misspelled ("ol" for "old", "doig" for "dog") so Check It has something to
    /// flag. Sentence-cased ("The", not "the") so the only issue Check It can flag is spelling —
    /// a lowercase sentence start would also trigger a grammar auto-correction that RW applies
    /// live regardless of which suggestion button is clicked, making the test pass for the wrong
    /// reason.
    /// </summary>
    private const string MisspelledText = "The lazy ol doig";

    /// <summary>
    /// Check It's default suggestion for "ol" is "oil", not this — the test deliberately picks a
    /// different entry from the CheckItListSuggestions dropdown to prove the selection is real,
    /// not just whatever the FixIssueButton already showed by default.
    /// </summary>
    private const string ExpectedCorrectedWord = "old";

    private const string PageHeading = "Read&Write Check It Test";

    /// <summary>Max time to wait for the Check It correction to reach the Chrome DOM after the dialog closes.</summary>
    private static readonly TimeSpan CorrectionInsertionTimeout = TimeSpan.FromSeconds(15);

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        EnsureNoStaleChrome();
    }

    [Test]
    public void Chrome_MisspelledText_CheckIt_AcceptSuggestion_CorrectsWordInDocument()
    {
        var pageServer = new LocalhostTestPageServer(LocalhostTestPageServer.CheckItPage);
        TestContext.WriteLine($"Localhost Check It test page server started at: {pageServer.BaseUrl}");

        try
        {
            var chromeWindow = Evidence.Step("Launch Google Chrome and wait for the main window", () =>
            {
                var chromeApp = Apps.LaunchChrome();
                return chromeApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
                    ?? throw new InvalidOperationException(
                        "Chrome main window not found within the timeout. " +
                        "Ensure Chrome is installed and the agent has an interactive desktop session.");
            });

            var browser = new ChromeBrowser(chromeWindow);
            TestContext.WriteLine($"Chrome window ready: '{chromeWindow.Title}'");

            // Give the RW Desktop Support extension time to establish its Native Messaging connection to RW.
            TestContext.WriteLine("Waiting for RW extension to connect to RW app...");
            System.Threading.Thread.Sleep(5000);

            Evidence.Step($"Navigate to the localhost Check It test page ({pageServer.BaseUrl})", () =>
            {
                browser.NavigateAndWaitFor(pageServer.BaseUrl, PageHeading, TimeSpan.FromSeconds(30));
            });

            // Reload forces the extension to re-inject its content scripts into the page.
            Evidence.Step("Reload page to ensure RW extension content scripts are active", () =>
            {
                browser.ReloadAndWaitFor(PageHeading, TimeSpan.FromSeconds(30));
            });

            var page = new CheckItTestPage(browser);

            Evidence.Step($"Type '{MisspelledText}' into the textarea", () =>
            {
                page.TypeText(MisspelledText);
            });

            // Resolve and expand the toolbar before selecting: window resolution foregrounds Read&Write.
            var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);
            Evidence.Step("Find the Check It toolbar button", () =>
                Assert.That(toolbar.TryGetCheckItButton(), Is.Not.Null, "Check It button not found."));

            Evidence.Step("Click at the front of the text, then select all of it", () =>
            {
                browser.FocusPage();
                page.ClickAtStartOfText();
                page.SelectAll();
                Evidence.Step("Allow the Chrome selection to reach Read&Write (1 second)", () =>
                    Thread.Sleep(TimeSpan.FromSeconds(1)));
            });

            Evidence.AttachScreensWithElement(chromeWindow, "Chrome page with misspelled text selected, before Check It");

            var checkItWindow = Evidence.Step("Click Check It on the Read&Write toolbar", () =>
            {
                try
                {
                    toolbar.ClickCheckIt();
                    return ReadWriteCheckItDialog.WaitUntilVisible(SharedReadAndWriteApp, Apps.Automation);
                }
                catch
                {
                    Evidence.AttachScreensWithElement(chromeWindow,
                        "Full desktop after Check It launch failed, before teardown");
                    throw;
                }
            });

            Assert.That(
                checkItWindow.IsAvailable,
                Is.True,
                "The Check It window was found but is no longer available.");

            Evidence.AttachElement(checkItWindow, "Check It dialog — issue detected");

            // The FixIssueButton shows a default suggestion first ("oil" for "ol"), which is not
            // the word this test wants. Search the CheckItSuggestionListBox for the exact word we
            // want, click that specific item, and confirm the FixIssueButton's caption actually
            // changes to it before clicking the FixIssueButton itself to apply the fix.
            var suggestionItem = Evidence.Step(
                $"Find the '{ExpectedCorrectedWord}' suggestion in the CheckItSuggestionListBox",
                () => ReadWriteCheckItDialog.WaitForSuggestionListItem(checkItWindow, ExpectedCorrectedWord));

            TestContext.WriteLine(
                $"Suggestion list item: [{suggestionItem.ControlType}] Name='{suggestionItem.Name}' "
                + $"AutomationId='{suggestionItem.AutomationId}'");

            Evidence.Step(
                $"Click the '{ExpectedCorrectedWord}' suggestion in the dropdown",
                () => suggestionItem.Click());

            var fixIssueButton = Evidence.Step(
                $"Confirm the FixIssueButton now shows '{ExpectedCorrectedWord}'",
                () => ReadWriteCheckItDialog.WaitForFixIssueButtonToShow(checkItWindow, ExpectedCorrectedWord));

            TestContext.WriteLine($"FixIssueButton caption after selection: '{fixIssueButton.Name}'");

            Evidence.Step(
                "Click the FixIssueButton to apply the correction",
                () => fixIssueButton.Click());

            Evidence.Step(
                "Close the Check It window",
                () => ReadWriteCheckItDialog.Close(checkItWindow));

            ReadWriteCheckItDialog.WaitUntilClosed(SharedReadAndWriteApp, Apps.Automation);

            // Closing the dialog only confirms RW itself has finished; the corrected text still has to
            // travel back through Native Messaging into the Chrome extension and the page's DOM.
            var documentText = Evidence.Step(
                "Wait for the corrected word to reach the Chrome page, then read the textarea value",
                () =>
                {
                    var applied = WaitUntilTextareaContains(page, ExpectedCorrectedWord, CorrectionInsertionTimeout);
                    var text = page.GetValue();

                    Assert.That(
                        applied, Is.True,
                        $"Read&Write did not apply the '{ExpectedCorrectedWord}' correction to the textarea "
                        + $"within {CorrectionInsertionTimeout.TotalSeconds:0}s. Textarea value: '{text}'.");

                    return text;
                });

            Evidence.AttachScreensWithElement(chromeWindow, "Chrome page after accepting the Check It suggestion");

            TestContext.WriteLine($"Typed text     : '{MisspelledText}'");
            TestContext.WriteLine($"Textarea value : '{documentText}'");

            Assert.That(
                documentText, Does.Contain(ExpectedCorrectedWord),
                $"Expected '{ExpectedCorrectedWord}' to appear in the Chrome document after accepting the "
                + $"Check It suggestion. Textarea value: '{documentText}'.");
        }
        finally
        {
            pageServer.Dispose();
        }
    }

    /// <summary>
    /// Polls the textarea until it contains <paramref name="expectedWord"/> or the timeout elapses.
    /// Case-sensitive: the original misspelled text already contains a lowercase "the", so an
    /// ignore-case check would match immediately and never actually wait for the capitalized
    /// correction to arrive.
    /// </summary>
    private static bool WaitUntilTextareaContains(
        CheckItTestPage page,
        string expectedWord,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var value = page.GetValue();
            if (value.Contains(expectedWord, StringComparison.Ordinal))
                return true;
            System.Threading.Thread.Sleep((int)RwConfiguration.ShortUiPoll.TotalMilliseconds);
        }
        return false;
    }
}
