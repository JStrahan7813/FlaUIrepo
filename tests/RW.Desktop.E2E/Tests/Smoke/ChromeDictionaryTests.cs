using NUnit.Framework;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies that the Read&amp;Write Dictionary looks up a word selected in a Chrome web page:
/// the Dictionary window opens, and the word it shows is the word that was selected.
/// </summary>
/// <remarks>
/// The page is served from <see cref="LocalhostTestPageServer"/> rather than a public site, so the
/// word under test cannot change underneath the assertion. The lookup itself travels through the
/// RW Desktop Support Chrome extension's Native Messaging channel, which is what makes this
/// different from the Word and Notepad Dictionary tests.
/// </remarks>
public sealed class ChromeDictionaryTests : RwSharedReadAndWriteTestBase
{
    /// <summary>The word on the test page, and therefore the word the Dictionary must show.</summary>
    private const string WordToLookUp = LocalhostTestPageServer.DictionaryWord;

    /// <summary>Heading on the test page, used to confirm the page loaded.</summary>
    private const string PageHeading = "Read&Write Dictionary Test";

    private static readonly TimeSpan PageLoadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SelectionTimeout = TimeSpan.FromSeconds(5);

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        EnsureNoStaleChrome();
    }

    [Test]
    public async Task Chrome_SelectWord_DictionaryToolbar_OpensDictionaryDialog()
    {
        var pageServer = new LocalhostTestPageServer(LocalhostTestPageServer.DictionaryPage);
        TestContext.WriteLine($"Localhost test page server started at: {pageServer.BaseUrl}");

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
            System.Threading.Thread.Sleep(1000);

            Evidence.Step($"Navigate to the localhost test page ({pageServer.BaseUrl})", () =>
            {
                browser.NavigateAndWaitFor(pageServer.BaseUrl, PageHeading, PageLoadTimeout);
            });

            // Reload forces the extension to re-inject its content scripts into the page.
            Evidence.Step("Reload page to ensure RW extension content scripts are active", () =>
            {
                browser.ReloadAndWaitFor(PageHeading, PageLoadTimeout);
            });

            // Resolve the toolbar and InvokePattern before selecting; neither may take focus afterwards.
            var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);
            var dictionaryInvoke = Evidence.Step("Find the Dictionary toolbar action", () =>
                toolbar.TryGetDictionaryButton()?.Patterns.Invoke.PatternOrDefault
                ?? throw new InvalidOperationException("Dictionary button must support UIA Invoke to preserve Chrome focus."));

            Evidence.Step($"Select '{WordToLookUp}' in the page", () =>
            {
                var wordElement = browser.WaitForElementByName(WordToLookUp, PageLoadTimeout)
                    ?? throw new InvalidOperationException(
                        $"The word '{WordToLookUp}' was not found in the Chrome page. "
                        + "Check that the localhost test page loaded and is serving the Dictionary page.");

                browser.DoubleClickToSelectWord(wordElement);
                Evidence.Step("Allow the Chrome selection to reach Read&Write (1 second)", () =>
                    Thread.Sleep(TimeSpan.FromSeconds(1)));
            });

            var selectionMatched = browser.WaitUntilSelectionEquals(WordToLookUp, SelectionTimeout);
            var selectedText = browser.TryGetSelectedText();
            TestContext.WriteLine($"Page selection: '{selectedText ?? "(not exposed)"}'");

            // Chrome does not guarantee a document TextPattern, so an unreadable selection is not a
            // failure on its own - the looked-up word asserted below proves what was selected.
            if (selectedText is null)
            {
                TestContext.WriteLine(
                    "Chrome did not expose the page selection through UIA; relying on the Dictionary assertion.");
            }
            else
            {
                Assert.That(
                    selectionMatched, Is.True,
                    $"Expected '{WordToLookUp}' to be selected in the page, but the selection was '{selectedText}'.");
            }

            var dictionaryWindow = Evidence.Step("Click Dictionary on the Read&Write toolbar", () =>
            {
                dictionaryInvoke.Invoke();
                return ReadWriteDictionaryDialog.WaitUntilVisible(SharedReadAndWriteApp, Apps.Automation);
            });

            Assert.That(
                dictionaryWindow.IsAvailable, Is.True,
                "The Dictionary window was found but is no longer available.");
            Assert.That(
                dictionaryWindow.Title, Is.EqualTo(ReadWriteDictionaryDialog.WindowName).IgnoreCase,
                "A Read&Write window opened but it is not the Dictionary window.");

            Evidence.AttachScreensWithElement(
                dictionaryWindow,
                "Dictionary panel beside the Chrome page",
                delayBeforeCapture: TimeSpan.FromSeconds(2));

            string? lookedUpWord = null;
            Evidence.Step("Wait for the selected word in the Dictionary search field", () =>
            {
                Retry.WhileFalse(() =>
                {
                    lookedUpWord = null;
                    try
                    {
                        var searchBox = dictionaryWindow.FindFirstDescendant(cf => cf.ByAutomationId("txtWord"));
                        if (searchBox is not null)
                            lookedUpWord = (searchBox.Patterns.Value.IsSupported
                                ? searchBox.Patterns.Value.Pattern.Value.Value
                                : searchBox.AsTextBox().Text)?.Trim();
                    }
                    catch (System.Runtime.InteropServices.COMException) { }
                    catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { }
                    return string.Equals(lookedUpWord, WordToLookUp, StringComparison.OrdinalIgnoreCase);
                }, TimeSpan.FromSeconds(15), RwConfiguration.ShortUiPoll);
            });

            TestContext.WriteLine($"Word selected : '{WordToLookUp}'");
            TestContext.WriteLine($"Word looked up: '{lookedUpWord ?? "(null)"}'");

            if (!string.Equals(lookedUpWord, WordToLookUp, StringComparison.OrdinalIgnoreCase))
                Evidence.AttachScreensWithElement(dictionaryWindow, "Dictionary search field mismatch");

            Assert.That(
                lookedUpWord, Is.Not.Null,
                "Could not read the Dictionary search field 'txtWord' through UIA.");
            Assert.That(
                lookedUpWord, Is.EqualTo(WordToLookUp).IgnoreCase,
                $"The Dictionary search field 'txtWord' reads '{lookedUpWord}', expected '{WordToLookUp}'.");

            // Costs an OpenAI call on every run and fails outright without a key - the pipeline entry
            // for this scenario sets needsOpenAiKey: true for that reason.
            // The frame is taken with CaptureRegionOnly, not CheckAsync: an element capture is not
            // corrected for DPI, and on a multi-monitor desktop it photographs the wrong region.
            var frame = AiEyes.CaptureRegionOnly(
                dictionaryWindow.BoundingRectangle, "chrome_rw_dictionary_test.png");

            await Evidence.StepAsync(
                "Confirm the panel shows a definition (AI vision)",
                () => AiEyes.CheckCapturedAsync(
                    frame,
                    "This is a dictionary panel. Does it show a definition of the word in its search "
                    + "box? Answer No if it shows no definition, or says that no definitions were "
                    + "found. Answer Yes or No only.",
                    "Yes",
                    0,
                    "high"));

            Evidence.Step("Close the Dictionary panel", () =>
            {
                dictionaryWindow.Close();
                ReadWriteDictionaryDialog.WaitUntilClosed(SharedReadAndWriteApp, Apps.Automation);
            });
        }
        finally
        {
            pageServer.Dispose();
        }
    }
}
