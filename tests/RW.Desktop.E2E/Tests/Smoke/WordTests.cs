using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Tests that exercise Read&amp;Write functionality within Microsoft Word.
/// Word is launched fresh per test and closed on teardown via <see cref="RwTestBase"/>.
/// </summary>
public sealed class WordTests : RwTestBase
{
    [Test]
    public void Word_Launch_NewDocumentIsReady()
    {
        TestContext.WriteLine("Launching Microsoft Word...");
        var wordApp = Apps.LaunchWord();

        // Poll all top-level Word windows until one exposes a document pane.
        // This handles the "Opening - Microsoft Word" loading phase where the initial
        // window HWND does not yet contain document content.
        TestContext.WriteLine("Waiting for Word document window...");
        var wordWindow = WordDocument.WaitForDocumentWindow(wordApp, Apps.Automation)
            ?? throw new InvalidOperationException(
                "Word did not open a document window within the timeout. " +
                "Ensure Word is installed and opens a blank document on launch.");

        TestContext.WriteLine($"Word document window ready: '{wordWindow.Title}'");

        var doc = new WordDocument(wordWindow);

        Assert.That(
            doc.IsDocumentReady(TimeSpan.FromSeconds(10)),
            Is.True,
            "Word document pane not found.");

        TestContext.WriteLine("Word new document is ready.");
    }

    [Test]
    public void Word_TypeText_AppearsInDocument()
    {
        const string textToType = "Hello from automated test";

        TestContext.WriteLine("Launching Microsoft Word...");
        var wordApp = Apps.LaunchWord();

        TestContext.WriteLine("Waiting for Word document window...");
        var wordWindow = WordDocument.WaitForDocumentWindow(wordApp, Apps.Automation)
            ?? throw new InvalidOperationException(
                "Word did not open a document window within the timeout.");

        TestContext.WriteLine($"Word document window ready: '{wordWindow.Title}'");

        var doc = new WordDocument(wordWindow);

        TestContext.WriteLine($"Typing: '{textToType}'...");
        doc.TypeText(textToType);

        TestContext.WriteLine("Verifying text appeared in document...");
        var documentText = doc.GetDocumentText();
        TestContext.WriteLine($"Document text: '{documentText}'");

        Assert.That(documentText, Does.Contain(textToType),
            "Typed text was not found in the Word document.");

        TestContext.WriteLine("Text verified successfully.");
    }
}
