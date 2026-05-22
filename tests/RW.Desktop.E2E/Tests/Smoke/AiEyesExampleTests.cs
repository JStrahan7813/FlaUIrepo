using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Example of vision-based assertions (OpenAI + FlaUI screenshot). Run explicitly in the test explorer; requires <c>OPENAI_API_KEY</c> or <c>gptKey</c>.
/// </summary>
public sealed class AiEyesExampleTests : RwSharedReadAndWriteTestBase
{
    [Test]
    [Explicit("Calls the OpenAI API (cost). Set gptKey or OPENAI_API_KEY.")]
    public async Task ReadAndWrite_Window_AiEyes_YesNo()
    {
        // Dictionary (and similar tools) only show on the R&W UIA tree when a supported app has text
        // in context — same setup as Notepad_SelectWord_DictionaryToolbar_OpensDictionaryDialog.
        var notepadApp = Apps.LaunchNotepad();
        var notepadWindow = notepadApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException("Notepad main window not found.");
        var doc = new NotepadDocument(notepadWindow);
        doc.TypeText("hello");
        doc.SelectAll();

        var toolbar = GetReadAndWriteToolbar();
        Assert.That(
            toolbar.TryGetDictionaryButton(),
            Is.Not.Null,
            "Dictionary button should be available before the vision check (toolbar loaded).");
        var window = GetReadAndWriteWindow();
        // Avoid brittle prompts about toolbar/title bar — Read&Write may not look like a classic framed window in a capture.
        await AiEyes.CheckAsync(
            window,
            "Does the Read And Write toolbar contain a play and stop button? Answer Yes or No only.",
            "Yes",
            "ReadWrite_window_ai_eyes.png",
            0,
            "high");
    }
}
