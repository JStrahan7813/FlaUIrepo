using Allure.Net.Commons;
using FlaUI.Core.AutomationElements;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>Requires an English Workplace profile and WorkplaceSuite beside the selected RW executable.</summary>
[Category("WorkplaceSuite")]
public sealed class WordWorkplaceSuiteTests : RwSharedReadAndWriteTestBase
{
    private Window? _suiteWindow;
    private bool _suiteLaunchAttempted;

    [SetUp]
    public void PrepareWord()
    {
        _suiteLaunchAttempted = false;
        EnsureNoStaleWord();
    }

    [TearDown]
    public void CloseWorkplaceWindow()
    {
        try { _suiteWindow?.Close(); }
        catch (Exception ex) { TestContext.WriteLine($"Could not close Workplace Suite window: {ex.Message}"); }
        finally
        {
            // Discovery can fail after the standalone app has already opened. It is not
            // tracked by AppManager, so clean it up independently of the discovered window.
            if (_suiteLaunchAttempted)
            {
                RwProcessLookup.KillIfRunning("Workplace Suite");
                // Closing Suite early can make Read&Write crash; dismiss that dialog so it cannot break later tests.
                RwCrashDialog.DismissIfPresent(Apps.Automation);
            }
            _suiteWindow = null;
            _suiteLaunchAttempted = false;
        }
    }

    [Test]
    public async Task Word_SelectText_SummariesToolbar_ProducesOutput()
    {
        var suitePath = Path.Combine(
            Path.GetDirectoryName(RwConfiguration.ReadAndWriteExecutablePath)
            ?? throw new InvalidOperationException("Read&Write executable path is not configured."),
            "WorkplaceSuite", "Workplace Suite.exe");
        Assert.That(File.Exists(suitePath), Is.True, $"Workplace Suite is required beside Read&Write: {suitePath}");

        const string input = "The Cedar community garden will open beside the library in June. "
            + "Volunteers will grow vegetables, collect rainwater and run weekly gardening workshops. "
            + "The project will provide fresh food and a meeting place for neighbours.";

        var wordWindow = Evidence.Step("Launch Microsoft Word", () =>
            WordDocument.WaitForDocumentWindow(Apps.LaunchWord(), Apps.Automation)
            ?? throw new InvalidOperationException("Word did not open a document window."));
        var document = new WordDocument(wordWindow);
        var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);
        var toolbarWindow = GetReadAndWriteWindow();

        Evidence.Step("Enter the Word text", () => document.TypeText(input));

        Evidence.Step("Click Summaries and immediately capture the toolbar", () =>
        {
            RwProcessLookup.KillIfRunning("Workplace Suite");
            _suiteLaunchAttempted = true;
            toolbar.ClickSummaries(beforeInvoke: () => Evidence.Step("Focus Word and select the source before clicking Summaries", () =>
            {
                WindowFocus.BringToForeground(wordWindow);
                document.SelectAll();
                Assert.That(document.WaitUntilSelectionEquals(input, TimeSpan.FromSeconds(5)), Is.True,
                    "Word must have the complete input selected immediately before clicking Summaries.");
                Evidence.Step("Allow Read&Write to process the Word selection (3 seconds)", () =>
                    Thread.Sleep(TimeSpan.FromSeconds(3)));
                Evidence.Step("Capture Word after selecting the source text", () =>
                    AttachDiagnosticFrame(wordWindow, "word_summaries_selection.png"));
            }));
            AttachDiagnosticFrame(toolbarWindow, "word_summaries_toolbar_loading.png");
        });

        await Evidence.StepAsync("Allow Summaries to produce output (20 seconds)",
            () => Task.Delay(TimeSpan.FromSeconds(20)));
        _suiteWindow = Evidence.Step("Find Summaries after the first attempt", () =>
            WorkplaceSuitePanel.FindWindow(Apps.Automation, suitePath, "Copy content to clipboard"));
        var hasOutput = Evidence.Step("Check whether Summaries has output", () =>
            _suiteWindow is not null && new WorkplaceSuitePanel(_suiteWindow).HasSummariesOutput());
        if (!hasOutput)
        {
            Evidence.Step("Capture the screen before retrying Summaries", () =>
                Evidence.AttachScreensWithElement(_suiteWindow ?? wordWindow,
                    "Summaries without output after 20 seconds, before retry"));
            Evidence.Step("Click Summaries again with all Word text selected", () =>
                toolbar.ClickSummaries(beforeInvoke: () =>
                {
                    WindowFocus.BringToForeground(wordWindow);
                    document.SelectAll();
                    Assert.That(document.WaitUntilSelectionEquals(input, TimeSpan.FromSeconds(5)), Is.True,
                        "Word must have the complete input selected before retrying Summaries.");
                    Evidence.Step("Allow Read&Write to process the Word selection (3 seconds)", () =>
                        Thread.Sleep(TimeSpan.FromSeconds(3)));
                    AttachDiagnosticFrame(wordWindow, "word_summaries_retry_selection.png");
                }));
            await Evidence.StepAsync("Allow Summaries to produce output after retry (20 seconds)",
                () => Task.Delay(TimeSpan.FromSeconds(20)));
            _suiteWindow = Evidence.Step("Find Summaries after retry", () =>
                WorkplaceSuitePanel.FindWindow(Apps.Automation, suitePath, "Copy content to clipboard"));
        }
        if (_suiteWindow is null)
            throw new InvalidOperationException("Summaries window was not found after the attempts.");

        await Evidence.StepAsync("Wait for Summaries loading to finish and verify the summary (AI vision)", async () =>
        {
            var outputFrame = await WaitForSummariesLoadingToFinishAsync(_suiteWindow);
            await AiEyes.CheckCapturedAsync(outputFrame,
                "Is the Read&Write Summaries window open, and does its \"Customised for you\" area show "
                + "generated summary text (one or more readable sentences)? "
                + "The summary may be short or generic and does not need to repeat the source wording. "
                + "Answer No only if the area shows a loading spinner, a \"Crafting your new perspective\" "
                + "placeholder, an error message, or is empty. Reply with exactly Yes or No.",
                "Yes", 0, "high");
        });
    }

    private static async Task<string> WaitForSummariesLoadingToFinishAsync(Window window)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var sinceWindowSeen = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                timeout.Token.ThrowIfCancellationRequested();
                WindowFocus.BringToForeground(window);
                var frame = AiEyes.CaptureRegionOnly(window.BoundingRectangle,
                    $"word_summaries_loading_{attempt}.png");
                var frameName = $"Summaries loading check {attempt} (+{sinceWindowSeen.Elapsed.TotalSeconds:F1}s since window found)";
                TestContext.AddTestAttachment(frame, frameName);
                AllureApi.AddAttachment(frameName, "image/png", frame);
                var pngBytes = await File.ReadAllBytesAsync(frame, timeout.Token);
                var rawResponse = (await AiEyes.AskAboutImageAsync(Convert.ToBase64String(pngBytes),
                    "Is a loading/progress spinner visible on the large black Apply Lens button "
                    + "in the Summaries window? Inspect the button itself. Reply with exactly Yes or No.",
                    0, "high", timeout.Token))?.Trim();
                timeout.Token.ThrowIfCancellationRequested();
                TestContext.WriteLine(
                    $"[AiEyes] Summaries loading check {attempt} at +{sinceWindowSeen.Elapsed.TotalSeconds:F1}s: {rawResponse ?? "(null)"}");
                // Models often add punctuation ("Yes."); normalise before validating.
                var response = rawResponse?.Trim().TrimEnd('.', '!', ' ');
                Assert.That(response, Is.AnyOf("Yes", "No").IgnoreCase,
                    $"The loading check must return Yes or No (raw: '{rawResponse}').");
                if (string.Equals(response, "No", StringComparison.OrdinalIgnoreCase))
                    return frame;

                await Evidence.StepAsync("Summaries is loading; wait 10 seconds before checking again", () =>
                    Task.Delay(TimeSpan.FromSeconds(10), timeout.Token));
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            Evidence.AttachScreensWithElement(window,
                $"Summaries after the 60-second AI loading timeout (+{sinceWindowSeen.Elapsed.TotalSeconds:F1}s since window found)");
            throw new InvalidOperationException(
                "AI vision did not confirm that the Summaries loading spinner disappeared within 60 seconds.");
        }
    }

    private static void AttachDiagnosticFrame(AutomationElement element, string fileName)
    {
        var path = AiEyes.CaptureRegionOnly(element.BoundingRectangle, fileName);
        TestContext.AddTestAttachment(path, fileName);
        AllureApi.AddAttachment(fileName, "image/png", path);
        TestContext.WriteLine($"Diagnostic screenshot: {path}");
    }
}
