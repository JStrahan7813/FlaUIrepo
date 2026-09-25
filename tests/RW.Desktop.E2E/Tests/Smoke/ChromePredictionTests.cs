using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies that the Read&amp;Write Prediction tool completes a part-typed word inside a
/// Chrome web page (a deterministic localhost page with a <c>&lt;textarea id="prediction-input"&gt;</c>),
/// through both of the ways a user can accept a suggestion: clicking it, and pressing its function key.
/// </summary>
/// <remarks>
/// <para>
/// Three product behaviours shape these tests:
/// </para>
/// <list type="number">
///   <item>
///     Suggestions are produced from Read&amp;Write's keyboard hook, so the text must be typed as
///     real keystrokes. A clipboard paste — the normal way this suite enters text — fills the
///     textarea but predicts nothing.
///   </item>
///   <item>
///     Opening the Prediction window activates it, taking the foreground away from Chrome. Chrome
///     has to be re-focused before typing.
///   </item>
///   <item>
///     Which words are offered depends on the prediction word banks in use and on words the profile
///     has learned from earlier typing, so no fixed word can be required. These tests assert what
///     the panel actually offered, then assert that the word they chose is what reached the textarea.
///   </item>
/// </list>
/// </remarks>
public sealed class ChromePredictionTests : RwSharedReadAndWriteTestBase
{
    /// <summary>Part-typed word. Long enough to constrain the suggestions, short enough to type quickly.</summary>
    private const string TypedPrefix = "automa";

    /// <summary>Preferred completion when the panel offers it; any other completion is accepted.</summary>
    private const string PreferredWord = "automation";

    /// <summary>Heading on the test page, used to confirm the page loaded.</summary>
    private const string PageHeading = "Read&Write Prediction Test";

    private static readonly TimeSpan SuggestionTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan InsertionTimeout = TimeSpan.FromSeconds(15);

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        EnsureNoStaleChrome();
    }

    [Test]
    public void Chrome_TypePartialWord_ClickPrediction_InsertsCompletedWord()
    {
        RunPredictionScenario(
            "clicking the suggestion",
            (page, panel, suggestion) => panel.ClickSuggestion(suggestion));
    }

    [Test]
    public void Chrome_TypePartialWord_FunctionKeyPrediction_InsertsCompletedWord()
    {
        RunPredictionScenario(
            "pressing the suggestion's function key",
            (page, panel, suggestion) =>
            {
                // The Prediction window took the foreground when it opened; PressFunctionKey
                page.Focus();
                page.PressFunctionKey(suggestion.Position);
            });
    }

    /// <summary>
    /// Drives the whole scenario, leaving only the way the suggestion is accepted to the caller.
    /// </summary>
    /// <param name="mechanismDescription">How the suggestion is accepted, for the Allure step name.</param>
    /// <param name="acceptSuggestion">Accepts the chosen suggestion.</param>
    private void RunPredictionScenario(
        string mechanismDescription,
        Action<PredictionTestPage, ReadWritePredictionPanel, PredictionSuggestion> acceptSuggestion)
    {
        var pageServer = new LocalhostTestPageServer(BuildHtmlPage());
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
                browser.NavigateAndWaitFor(pageServer.BaseUrl, PageHeading, TimeSpan.FromSeconds(30));
            });

            // Reload forces the extension to re-inject its content scripts into the page.
            Evidence.Step("Reload page to ensure RW extension content scripts are active", () =>
            {
                browser.ReloadAndWaitFor(PageHeading, TimeSpan.FromSeconds(30));
            });

            var page = new PredictionTestPage(browser);

            // Resolve the toolbar before anything is typed. Resolving it foregrounds the Read&Write
            // window, and doing that after typing would disturb the state the prediction engine tracks.
            var toolbar = Evidence.Step(
                "Attach to the Read&Write toolbar",
                GetReadAndWriteToolbar);

            var predictionWindow = Evidence.Step("Click Prediction on the Read&Write toolbar", () =>
            {
                toolbar.ClickPrediction();
                return ReadWritePredictionPanel.WaitUntilVisible(SharedReadAndWriteApp, Apps.Automation);
            });

            Assert.That(
                predictionWindow.IsAvailable,
                Is.True,
                "The Prediction window was found but is no longer available.");

            var panel = new ReadWritePredictionPanel(predictionWindow);
            Evidence.AttachElement(predictionWindow, "Prediction panel — opened");
            TestContext.WriteLine($"Prediction window bounds: {predictionWindow.BoundingRectangle}");

            Evidence.Step($"Type '{TypedPrefix}' into the textarea as keystrokes", () =>
            {
                // The Prediction window activated itself when it opened; typing would otherwise go to it.
                page.Focus();
                page.Type(TypedPrefix);
            });

            var suggestions = Evidence.Step("Wait for Prediction to catch up with the typed text", () =>
            {
                var deadline = DateTime.UtcNow + SuggestionTimeout;
                IEnumerable<PredictionSuggestion> latest = Array.Empty<PredictionSuggestion>();

                while (DateTime.UtcNow < deadline)
                {
                    latest = panel.WaitForSuggestions(RwConfiguration.ShortUiPoll);

                    if (latest.Any(s =>
                            s.Word.StartsWith(TypedPrefix, StringComparison.OrdinalIgnoreCase)))
                    {
                        break;
                    }

                    Thread.Sleep((int)RwConfiguration.ShortUiPoll.TotalMilliseconds);
                }

                var evaluated = latest.ToList();

                TestContext.WriteLine(
                    $"Suggestions evaluated: "
                    + $"{string.Join(", ", evaluated.Select(s => $"{s.FunctionKey} = {s.Word}"))}");

                return evaluated;
            });

            Evidence.AttachScreensWithElement(chromeWindow, "Prediction panel beside the Chrome page");

            Assert.That(
                suggestions, Is.Not.Empty,
                $"The Prediction panel offered no words after typing '{TypedPrefix}'. "
                + "The panel pads its list with blank entries, so an empty result here means the engine "
                + "predicted nothing — check that the keystrokes reached the textarea and that a prediction "
                + "word bank is in use in the staged settings profile.");

            var completions = suggestions
                .Where(s => s.Word.StartsWith(TypedPrefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (completions.Count == 0)
            {
                var evaluatedSnapshot = string.Join(
                    ", ",
                    suggestions.Select(s => $"{s.FunctionKey} = {s.Word}"));

                var currentSnapshot = panel.GetSuggestionSnapshot();

                Assert.Fail(
                    $"The Prediction panel did not catch up with '{TypedPrefix}' within "
                    + $"{SuggestionTimeout.TotalSeconds:0}s. "
                    + $"Evaluated suggestions: {evaluatedSnapshot}. "
                    + $"Current panel suggestions: {currentSnapshot}");
            }

            var target = completions.FirstOrDefault(
                         s => string.Equals(s.Word, PreferredWord, StringComparison.OrdinalIgnoreCase))
                     ?? completions[0];

            Evidence.Note($"Chose suggestion {target} out of {suggestions.Count} offered");

            Evidence.Step($"Accept '{target.Word}' by {mechanismDescription}", () =>
                acceptSuggestion(page, panel, target));

            var textareaValue = Evidence.Step("Read the textarea value back from the page", () =>
            {
                var inserted = WaitUntilTextareaContains(page, target.Word, InsertionTimeout);
                var text = page.GetValue();

                Assert.That(
                    inserted, Is.True,
                    $"Read&Write did not insert '{target.Word}' into the textarea within "
                    + $"{InsertionTimeout.TotalSeconds:0}s. Textarea value: '{text}'.");

                return text;
            });

            Evidence.AttachScreensWithElement(chromeWindow, "Chrome page after the word was inserted");

            TestContext.WriteLine($"Typed prefix   : '{TypedPrefix}'");
            TestContext.WriteLine($"Word chosen    : '{target.Word}' ({target.FunctionKey})");
            TestContext.WriteLine($"Textarea value : '{textareaValue}'");

            // Read&Write replaces the typed fragment rather than appending to it, and appends a trailing
            // space when Prediction/optInsertSpaceAfterPred is on. The textarea started empty, so the
            // completed word must be the first thing in it — that is what proves the fragment was
            // replaced instead of leaving "automaautomation" behind.
            Assert.That(
                textareaValue.TrimStart(), Does.StartWith(target.Word).IgnoreCase,
                $"'{target.Word}' reached the textarea but the typed fragment '{TypedPrefix}' was not "
                + $"replaced. Textarea value: '{textareaValue}'.");
        }
        finally
        {
            pageServer.Dispose();
        }
    }

    /// <summary>
    /// Builds the minimal deterministic HTML page: a heading and a single
    /// <c>&lt;textarea id="prediction-input"&gt;</c> that the test focuses and types into.
    /// The textarea is positioned on the right side of the window so the Read&amp;Write
    /// prediction popup cannot cover the typed text.
    /// </summary>
    private static string BuildHtmlPage()
    {
        return """
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8" />
                <title>Read&amp;Write Prediction Test Page</title>
            </head>
            <body  style="text-align: center;">
                <h1>Read&amp;Write Prediction Test</h1>
                <textarea id="prediction-input" aria-label="Prediction input" style="width: 400px; height: 200px;"></textarea>
            </body>
            </html>
            """;
    }

    /// <summary>
    /// Polls the textarea until it contains <paramref name="expectedWord"/> or the timeout elapses.
    /// </summary>
    private static bool WaitUntilTextareaContains(
        PredictionTestPage page,
        string expectedWord,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var value = page.GetValue();
            if (value.Contains(expectedWord, StringComparison.OrdinalIgnoreCase))
                return true;
            System.Threading.Thread.Sleep((int)RwConfiguration.ShortUiPoll.TotalMilliseconds);
        }
        return false;
    }
}
