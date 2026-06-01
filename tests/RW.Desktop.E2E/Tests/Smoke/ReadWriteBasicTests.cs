using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;
using RW.Desktop.E2E.Tests;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Read&amp;Write is prepared per test via <see cref="RwSharedReadAndWriteTestBase"/>:
/// fixture injection, launch, toolbar validation, and teardown cleanup.
/// </summary>
public sealed class ReadWriteBasicTests : RwSharedReadAndWriteTestBase
{
    [Test]
    public void ReadAndWrite_MainWindow_IsAvailable()
    {
        TestContext.WriteLine("Checking if Read&Write process is running...");
        Assert.That(SharedReadAndWriteApp.HasExited, Is.False, "Read&Write process has exited");
        TestContext.WriteLine("Read&Write is running");
        
        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();
        TestContext.WriteLine("Read&Write toolbar found and accessible");
        TestContext.WriteLine("Simple test completed successfully");
    }

    [Test]
    public void Notepad_SelectWord_DictionaryToolbar_OpensDictionaryDialog()
    {
        TestContext.WriteLine("Launching Notepad...");
        var notepadApp = Apps.LaunchNotepad();
        var notepadWindow = notepadApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException("Notepad main window not found.");
        
        TestContext.WriteLine("Preparing Notepad document...");
        var doc = new NotepadDocument(notepadWindow);
        doc.PrepareFreshDocument();
        
        TestContext.WriteLine("Typing 'hello'...");
        doc.TypeText("hello");
        
        TestContext.WriteLine("Selecting all text...");
        doc.SelectAll();
        
        TestContext.WriteLine("Waiting for text selection...");
        Assert.That(
            doc.WaitUntilSelectionEquals("hello", TimeSpan.FromSeconds(5)),
            Is.True,
            "Notepad text selection was not ready before clicking Dictionary.");

        // Resolve the toolbar after Notepad interaction so the window reference is fresh.
        TestContext.WriteLine("Getting Read&Write toolbar...");
        var toolbar = GetReadAndWriteToolbar();
        
        TestContext.WriteLine("Clicking Dictionary button...");
        toolbar.ClickDictionary();

        TestContext.WriteLine("Waiting for Dictionary dialog...");
        var dictionaryWindow = ReadWriteDictionaryDialog.WaitUntilVisible(SharedReadAndWriteApp, Apps.Automation);
        Assert.That(dictionaryWindow.IsAvailable, Is.True);
        Assert.That(dictionaryWindow.Title, Is.EqualTo(ReadWriteDictionaryDialog.WindowName).IgnoreCase);

        TestContext.WriteLine("Reading looked up word from Dictionary...");
        var lookedUpWord = ReadWriteDictionaryDialog.TryGetLookedUpWord(dictionaryWindow);
        const string expectedWord = "hello";
        TestContext.WriteLine($"Dictionary check: expected word='{expectedWord}'");
        TestContext.WriteLine($"Dictionary check: looked up word='{lookedUpWord ?? "(null)"}'");
        
        Assert.That(lookedUpWord, Is.Not.Null, "Could not read the looked-up word from the Dictionary panel.");
        Assert.That(lookedUpWord, Is.EqualTo(expectedWord).IgnoreCase,
            $"Dictionary panel shows '{lookedUpWord}' but expected '{expectedWord}' (the word typed into Notepad).");
    }
}
