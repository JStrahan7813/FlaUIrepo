using System.Diagnostics;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies that the Read&amp;Write Highlight toolbar button applies a yellow highlight in Word.
/// Used as a baseline to confirm RW highlight works outside of Chrome.
/// </summary>
public sealed class WordHighlightTests : RwSharedReadAndWriteTestBase
{
    private const string TestSentence = "The quick brown fox jumps over the lazy dog.";

    [SetUp]
    public void KillStaleWordProcesses()
    {
        foreach (var p in Process.GetProcessesByName("WINWORD"))
        {
            try { p.Kill(); } catch { /* best-effort */ }
        }
    }

    [Test]
    public async Task Word_SelectText_Highlight_AppearsYellow()
    {
        TestContext.WriteLine("Launching Microsoft Word...");
        var wordApp = Apps.LaunchWord();

        TestContext.WriteLine("Waiting for Word document window...");
        var wordWindow = WordDocument.WaitForDocumentWindow(wordApp, Apps.Automation)
            ?? throw new InvalidOperationException(
                "Word did not open a document window within the timeout.");

        TestContext.WriteLine($"Word document window ready: '{wordWindow.Title}'");
        var doc = new WordDocument(wordWindow);

        TestContext.WriteLine($"Typing test sentence into Word...");
        doc.TypeText(TestSentence);

        TestContext.WriteLine("Selecting all text...");
        doc.SelectAll();

        Assert.That(
            doc.WaitUntilSelectionEquals(TestSentence, TimeSpan.FromSeconds(5)),
            Is.True,
            $"Expected '{TestSentence}' to be selected before highlighting.");

        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();

        TestContext.WriteLine("Clicking Highlight button on the Read&Write toolbar...");
        toolbar.ClickHighlight();

        // Allow Word and RW time to apply the highlight formatting.
        System.Threading.Thread.Sleep(5000);

        // AiEyes.CheckAsync skips gracefully (Assert.Ignore) when no OpenAI API key is configured.
        TestContext.WriteLine("Capturing Word window and verifying yellow highlight via AI vision...");
        await AiEyes.CheckAsync(
            wordWindow,
            "Is any text in this Word document highlighted with a yellow background colour? Answer Yes or No only.",
            "Yes",
            "word_rw_highlight_test.png",
            0,
            "high");

        TestContext.WriteLine("Highlight verified — AI vision confirmed yellow highlight is present.");
    }
}
