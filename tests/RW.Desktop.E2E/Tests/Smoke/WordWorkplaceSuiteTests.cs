using Allure.Net.Commons;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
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
            if (_suiteLaunchAttempted) RwProcessLookup.KillIfRunning("Workplace Suite");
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

        var summariesButton = Evidence.Step("Click Summaries and immediately capture the toolbar", () =>
        {
            RwProcessLookup.KillIfRunning("Workplace Suite");
            _suiteLaunchAttempted = true;
            var button = toolbar.ClickSummaries(beforeInvoke: () => Evidence.Step("Focus Word and select the source before clicking Summaries", () =>
            {
                WindowFocus.BringToForeground(wordWindow);
                document.SelectAll();
                Assert.That(document.WaitUntilSelectionEquals(input, TimeSpan.FromSeconds(5)), Is.True,
                    "Word must have the complete input selected immediately before clicking Summaries.");
                Evidence.Step("Capture Word after selecting the source text", () =>
                    AttachDiagnosticFrame(wordWindow, "word_summaries_selection.png"));
            }));
            AttachDiagnosticFrame(toolbarWindow, "word_summaries_toolbar_loading.png");
            return button;
        });

        Evidence.Step("Confirm the Summaries toolbar button is disabled (UIA)", () =>
        {
            var disabled = Retry.WhileFalse(() => !summariesButton.IsEnabled,
                TimeSpan.FromSeconds(5), RwConfiguration.ShortUiPoll).Result;
            Assert.That(disabled, Is.True, "Summaries must disable its toolbar button after launch.");
        });

        _suiteWindow = Evidence.Step("Wait for Summaries", () =>
            WorkplaceSuitePanel.WaitForWindow(Apps.Automation, suitePath));
        await Evidence.StepAsync("Allow Summaries window to render (3 seconds)",
            () => Task.Delay(TimeSpan.FromSeconds(3)));
        var panel = new WorkplaceSuitePanel(_suiteWindow);
        Evidence.Step("Wait for Summaries output (Copy and Apply Lens enabled)", panel.WaitForOutput);
        await Evidence.StepAsync("Confirm Summaries is ready and displays the expected summary (AI vision)", () =>
        {
            WindowFocus.BringToForeground(_suiteWindow);
            var outputFrame = AiEyes.CaptureRegionOnly(_suiteWindow.BoundingRectangle, "word_summaries_output.png");
            return AiEyes.CheckCapturedAsync(outputFrame,
                "Answer in order: 1. Is the Read&Write Summaries window visibly open with the Apply Lens "
                + "button no longer showing a loading/progress spinner? "
                + $"2. Does its output contain a readable summary of this source: {input} "
                + "Reject placeholders, loading messages, errors and a full unchanged copy of the source. "
                + "Reply with exactly two Yes/No answers separated by one space (e.g. Yes Yes).",
                "Yes Yes", 0, "high");
        });
    }

    private static void AttachDiagnosticFrame(AutomationElement element, string fileName)
    {
        var path = AiEyes.CaptureRegionOnly(element.BoundingRectangle, fileName);
        TestContext.AddTestAttachment(path, fileName);
        AllureApi.AddAttachment(fileName, "image/png", path);
        TestContext.WriteLine($"Diagnostic screenshot: {path}");
    }
}
