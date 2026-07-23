using System.Diagnostics;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Tests that exercise Read&amp;Write functionality in combination with Microsoft Word.
/// Read&amp;Write is launched and validated per-test via <see cref="RwSharedReadAndWriteTestBase"/>.
/// </summary>
public sealed class WordWithReadWriteTests : RwSharedReadAndWriteTestBase
{
    [SetUp]
    public void KillStaleWordProcesses()
    {
        // A previous test run that aborted may have left WINWORD.EXE running on the CI agent.
        // A stale Word window can cause RW to attach to the wrong window and fail toolbar detection.
        foreach (var p in Process.GetProcessesByName("WINWORD"))
        {
            try { p.Kill(); } catch { /* best-effort */ }
        }
    }

    [Test]
    public void Word_SelectWord_DictionaryToolbar_OpensDictionaryDialog()
    {
        const string wordToLookUp = "hello";

        TestContext.WriteLine("Launching Microsoft Word...");
        var wordApp = Apps.LaunchWord();

        TestContext.WriteLine("Waiting for Word document window...");
        var wordWindow = WordDocument.WaitForDocumentWindow(wordApp, Apps.Automation)
            ?? throw new InvalidOperationException(
                "Word did not open a document window within the timeout.");

        TestContext.WriteLine($"Word document window ready: '{wordWindow.Title}'");
        var doc = new WordDocument(wordWindow);

        TestContext.WriteLine($"Typing '{wordToLookUp}' into Word...");
        doc.TypeText(wordToLookUp);

        TestContext.WriteLine("Selecting all text...");
        doc.SelectAll();

        TestContext.WriteLine("Waiting for text to be selected...");
        Assert.That(
            doc.WaitUntilSelectionEquals(wordToLookUp, TimeSpan.FromSeconds(5)),
            Is.True,
            $"Word text selection was not ready. Expected '{wordToLookUp}' to be selected.");

        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();

        TestContext.WriteLine("Clicking Dictionary button...");
        toolbar.ClickDictionary();

        TestContext.WriteLine("Waiting for Dictionary dialog...");
        var dictionaryWindow = ReadWriteDictionaryDialog.WaitUntilVisible(
            SharedReadAndWriteApp, Apps.Automation);

        Assert.That(dictionaryWindow.IsAvailable, Is.True);
        Assert.That(dictionaryWindow.Title, Is.EqualTo(ReadWriteDictionaryDialog.WindowName).IgnoreCase);

        TestContext.WriteLine("Reading looked-up word from Dictionary...");
        var lookedUpWord = ReadWriteDictionaryDialog.TryGetLookedUpWord(dictionaryWindow);

        var matched = string.Equals(lookedUpWord, wordToLookUp, StringComparison.OrdinalIgnoreCase);
        TestContext.WriteLine($"Word searched for : '{wordToLookUp}'");
        TestContext.WriteLine($"Word found        : '{lookedUpWord ?? "(null)"}'");
        TestContext.WriteLine($"Match             : {matched}");

        Assert.That(lookedUpWord, Is.Not.Null,
            "Could not read the looked-up word from the Dictionary panel.");
        Assert.That(lookedUpWord, Is.EqualTo(wordToLookUp).IgnoreCase,
            $"Dictionary shows '{lookedUpWord}' but expected '{wordToLookUp}'.");

        TestContext.WriteLine($"Dictionary lookup successful: '{lookedUpWord}'");
    }
}
