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
        
        // Pre-check: if Sign In button is visible, the test environment is not properly activated.
        // This can happen on build agents with different profile state or licensing setup.
        var signInButtonVisible = toolbar.IsSignInButtonVisible(TimeSpan.FromSeconds(3));
        if (signInButtonVisible)
        {
            TestContext.WriteLine("[RW_E2E] ERROR: Sign In button is visible in the Read&Write toolbar.");
            TestContext.WriteLine("[RW_E2E] This indicates the product is not activated (no valid license loaded from profile/registry).");
            TestContext.WriteLine("[RW_E2E] On build agents, ensure: (1) ProductCode written to HKLM before R&W launch (requires elevated tests)");
            TestContext.WriteLine("[RW_E2E]                       (2) License file present at configured RW_E2E_LICENSE_FIXTURE_PATH");
            TestContext.WriteLine("[RW_E2E]                       (3) User profile state includes valid license (/Texthelp/ReadAndWrite/12/)");
            throw new InvalidOperationException(
                "Read&Write Sign In button visible before Dictionary access. Product not activated. "
                + "See diagnostic messages above. "
                + "Run tests elevated or pre-sign-in Read&Write on the agent.");
        }
        
        TestContext.WriteLine("Clicking Dictionary button...");
        toolbar.ClickDictionary();

        TestContext.WriteLine("Checking for sign-in popup after Dictionary click...");
        var signInAfterClick = toolbar.IsSignInButtonVisible(TimeSpan.FromSeconds(2));
        if (signInAfterClick)
        {
            TestContext.WriteLine("[RW_E2E] SIGN-IN POPUP DETECTED after Dictionary click.");
            TestContext.WriteLine("[RW_E2E] The license does not grant Dictionary feature access in this environment.");
            TestContext.WriteLine("[RW_E2E] To fix on CI/CD: Use a license with Dictionary entitlements, or skip this test on build agents.");
            throw new InvalidOperationException(
                "Dictionary feature blocked by sign-in popup. "
                + "The license or build agent configuration does not support Dictionary access without interactive sign-in.");
        }

        TestContext.WriteLine("Waiting for Dictionary dialog...");
        var dictionaryWindow = ReadWriteDictionaryDialog.WaitUntilVisible(SharedReadAndWriteApp, Apps.Automation);
        Assert.That(dictionaryWindow.IsAvailable, Is.True);
        Assert.That(dictionaryWindow.Title, Is.EqualTo(ReadWriteDictionaryDialog.WindowName).IgnoreCase);

        TestContext.WriteLine("Reading looked up word from Dictionary...");
        var lookedUpWord = ReadWriteDictionaryDialog.TryGetLookedUpWord(dictionaryWindow);
        TestContext.WriteLine($"Dictionary looked up word: '{lookedUpWord ?? "(null)"}'");
        
        Assert.That(lookedUpWord, Is.Not.Null, "Could not read the looked-up word from the Dictionary panel.");
        Assert.That(lookedUpWord, Is.EqualTo("hello").IgnoreCase,
            $"Dictionary panel shows '{lookedUpWord}' but expected 'hello' (the word typed into Notepad).");
        TestContext.WriteLine($"Dictionary lookup successful, found expected word: '{lookedUpWord}'");
    }
}
