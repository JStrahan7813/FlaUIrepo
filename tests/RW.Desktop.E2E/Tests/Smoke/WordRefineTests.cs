using Allure.Net.Commons;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>Requires an English Workplace profile and WorkplaceSuite beside the selected RW executable.</summary>
[Category("WorkplaceSuite")]
public sealed class WordRefineTests : RwSharedReadAndWriteTestBase
{
    private Window? _suiteWindow;
    private bool _suiteLaunchAttempted;

    [SetUp]
    public void PrepareWord()
    {
        _suiteLaunchAttempted = false;
        Evidence.Step("Close leftover Workplace Suite processes before the Refine test", () =>
        {
            TestContext.WriteLine($"Workplace Suite running before test: {RwProcessLookup.IsRunning("Workplace Suite")}");
            RwProcessLookup.KillIfRunning("Workplace Suite");
            Assert.That(RwProcessLookup.IsRunning("Workplace Suite"), Is.False,
                "Workplace Suite processes from a previous test are still running; Refine requires a clean start.");
        });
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
    public async Task Word_SelectText_RefineToolbar_ProducesRewrittenMessage()
    {
        var suitePath = Path.Combine(
            Path.GetDirectoryName(RwConfiguration.ReadAndWriteExecutablePath)
            ?? throw new InvalidOperationException("Read&Write executable path is not configured."),
            "WorkplaceSuite", "Workplace Suite.exe");
        Assert.That(File.Exists(suitePath), Is.True, $"Workplace Suite is required beside Read&Write: {suitePath}");

        // Correct capitalisation prevents Word autocorrect from changing the source before comparison.
        const string input = "Hey, my train got cancelled so I will be late for the meeting.";

        var wordWindow = Evidence.Step("Launch Microsoft Word", () =>
            WordDocument.WaitForDocumentWindow(Apps.LaunchWord(), Apps.Automation)
            ?? throw new InvalidOperationException("Word did not open a document window."));
        var document = new WordDocument(wordWindow);
        var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);

        Evidence.Step("Enter the Word text", () => document.TypeText(input));

        // Keep Word in the foreground and allow Read&Write to receive its selection before opening Refine.
        WindowFocus.BringToForeground(wordWindow);
        document.SelectAll();
        await Evidence.StepAsync("Allow Read&Write to receive the Word selection (2 seconds)",
            () => Task.Delay(TimeSpan.FromSeconds(2)));

        Evidence.Step("Capture Word after selecting the source text", () => AttachDiagnosticFrame(wordWindow, "word_refine_selection.png"));
        Evidence.Step("Copy the selected text to the clipboard", () =>
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C));

        Evidence.Step("Click Refine", () =>
        {
            _suiteLaunchAttempted = true;
            toolbar.ClickRefine();
        });

        _suiteWindow = Evidence.Step("Wait for the Refine window", () => WorkplaceSuitePanel.WaitForRefineWindow(Apps.Automation, suitePath));

        var panel = new WorkplaceSuitePanel(_suiteWindow);

        // Wait for the selected message, not just any non-empty Edit value.
        await Evidence.StepAsync("Wait for Refine to load the selected text", async () =>
        {
            var actual = panel.TryGetInputText()?.Trim();
            for (var i = 0; i < 40 && actual != input; i++)
            {
                await Task.Delay(500);
                actual = panel.TryGetInputText()?.Trim();
            }
            TestContext.WriteLine($"Refine message input reads: '{actual ?? "<unavailable>"}'.");
            if (actual != input)
                Evidence.AttachScreensWithElement(_suiteWindow, "Refine input mismatch before Rewrite Message");
            Assert.That(actual, Is.EqualTo(input),
                "Refine must receive the selected Word message before Rewrite Message is clicked.");
        });

        // Scroll to expose the loaded input and Rewrite Message button for the next steps.
        await Evidence.StepAsync("Scroll Refine down to show the message input", ScrollRefineDownAsync);

        Evidence.Step("Capture the Refine window with the selected Word text", () =>
            AttachDiagnosticFrame(_suiteWindow, "word_refine_input.png"));

        Evidence.Step("Wait for the Rewrite Message button to be enabled", () => panel.WaitForRewriteMessageEnabled());
        // Keep the initial state as evidence before checking rewriting progress.
        Evidence.Step("Click Rewrite Message and immediately capture the Refine window", () =>
        {
            panel.ClickRewriteMessage();
            AttachDiagnosticFrame(_suiteWindow, "word_refine_rewrite_started.png");
        });
        await Evidence.StepAsync("Wait for Refine rewriting progress to finish (AI vision)",
            WaitForRewriteProgressAsync);

        // Scroll again after generation so the result text is visible in the screenshot sent to AI.
        await Evidence.StepAsync("Scroll Refine down to show the rewritten result", ScrollRefineDownAsync);

        // A rewrite may use different wording, so check similarity in meaning rather than exact equality.
        await Evidence.StepAsync("Confirm Refine produced rewritten output text (AI vision)", () =>
            AiEyes.CheckCapturedAsync(
                AiEyes.CaptureRegionOnly(_suiteWindow.BoundingRectangle, "word_refine_output.png"),
                "Does the Read&Write Refine window show a generated result section with readable text "
                + $"similar in meaning to this source message: {input} "
                + "Paraphrasing is allowed. Answer No if the result is unrelated to the source, "
                + "there is a loading spinner or progress indicator, a placeholder, an error message, "
                + "or no result text at all. Reply with exactly Yes or No.",
                "Yes", 0, "high"));
    }

    private async Task WaitForRewriteProgressAsync()
    {
        // Three checks: wait 10 seconds initially, then 20 seconds before each retry.
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var delaySeconds = attempt == 1 ? 10 : 20;
            await Evidence.StepAsync($"Wait {delaySeconds} seconds before Refine progress check {attempt}/3",
                () => Task.Delay(TimeSpan.FromSeconds(delaySeconds)));

            string? answer = null;
            await Evidence.StepAsync($"Check Refine button progress {attempt}/3 (AI vision)", async () =>
            {
                WindowFocus.BringToForeground(_suiteWindow!);
                var frame = AttachDiagnosticFrame(_suiteWindow!, $"word_refine_loading_{attempt}.png");
                var pngBytes = await File.ReadAllBytesAsync(frame);
                answer = (await AiEyes.AskAboutImageAsync(Convert.ToBase64String(pngBytes),
                    "Is a loading/progress spinner visible on the large submit button below Choose Tone "
                    + "in the Refine window? Inspect the button itself. Reply with exactly Yes or No.",
                    0, "high"))?.Trim().TrimEnd('.', '!');
                TestContext.WriteLine($"Refine progress check {attempt}/3: {answer ?? "<unavailable>"}");
                Assert.That(answer, Is.AnyOf("Yes", "No").IgnoreCase,
                    "The progress check must return Yes or No.");
            });

            if (string.Equals(answer, "No", StringComparison.OrdinalIgnoreCase))
                return;
        }

        Assert.Fail("Refine still shows progress after three checks with waits of 10, 20 and 20 seconds.");
    }

    private async Task ScrollRefineDownAsync()
    {
        WindowFocus.BringToForeground(_suiteWindow!);
        var bounds = _suiteWindow!.BoundingRectangle;
        Mouse.MoveTo(bounds.Right - 15, bounds.Top + bounds.Height / 2);
        Mouse.Scroll(-20);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
    }

    private static string AttachDiagnosticFrame(AutomationElement element, string fileName)
    {
        var path = AiEyes.CaptureRegionOnly(element.BoundingRectangle, fileName);
        TestContext.AddTestAttachment(path, fileName);
        AllureApi.AddAttachment(fileName, "image/png", path);
        TestContext.WriteLine($"Diagnostic screenshot: {path}");
        return path;
    }
}
