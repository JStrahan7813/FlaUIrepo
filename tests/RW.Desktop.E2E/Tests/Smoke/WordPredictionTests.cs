using System.Diagnostics;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies that the Read&amp;Write Prediction tool completes a part-typed word inside a Microsoft
/// Word document, through both of the ways a user can accept a suggestion: clicking it, and
/// pressing its function key.
/// </summary>
/// <remarks>
/// <para>
/// Three product behaviours shape these tests:
/// </para>
/// <list type="number">
///   <item>
///     Suggestions are produced from Read&amp;Write's keyboard hook, so the text must be typed as
///     real keystrokes. A clipboard paste — the normal way this suite enters text — fills the
///     document but predicts nothing.
///   </item>
///   <item>
///     Opening the Prediction window activates it, taking the foreground away from Word. Word has
///     to be re-focused before typing.
///   </item>
///   <item>
///     Which words are offered depends on the prediction word banks in use and on words the profile
///     has learned from earlier typing, so no fixed word can be required. These tests assert what
///     the panel actually offered, then assert that the word they chose is what reached the
///     document.
///   </item>
/// </list>
/// </remarks>
public sealed class WordPredictionTests : RwSharedReadAndWriteTestBase
{
    /// <summary>Part-typed word. Long enough to constrain the suggestions, short enough to type quickly.</summary>
    private const string TypedPrefix = "automa";

    /// <summary>Preferred completion when the panel offers it; any other completion is accepted.</summary>
    private const string PreferredWord = "automation";

    private static readonly TimeSpan SuggestionTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan InsertionTimeout = TimeSpan.FromSeconds(15);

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
    public void Word_TypePartialWord_ClickPrediction_InsertsCompletedWord()
    {
        RunPredictionScenario(
            "clicking the suggestion",
            (doc, panel, suggestion) => panel.ClickSuggestion(suggestion));
    }

    [Test]
    public void Word_TypePartialWord_FunctionKeyPrediction_InsertsCompletedWord()
    {
        RunPredictionScenario(
            "pressing the suggestion's function key",
            (doc, panel, suggestion) => doc.PressFunctionKey(suggestion.Position));
    }

    /// <summary>
    /// Drives the whole scenario, leaving only the way the suggestion is accepted to the caller.
    /// </summary>
    /// <param name="mechanismDescription">How the suggestion is accepted, for the Allure step name.</param>
    /// <param name="acceptSuggestion">Accepts the chosen suggestion.</param>
    private void RunPredictionScenario(
        string mechanismDescription,
        Action<WordDocument, ReadWritePredictionPanel, PredictionSuggestion> acceptSuggestion)
    {
        var wordWindow = Evidence.Step("Launch Microsoft Word and wait for a document", () =>
        {
            var wordApp = Apps.LaunchWord();
            return WordDocument.WaitForDocumentWindow(wordApp, Apps.Automation)
                ?? throw new InvalidOperationException(
                    "Word did not open a document window within the timeout.");
        });

        var doc = new WordDocument(wordWindow);
        TestContext.WriteLine($"Word document window ready: '{wordWindow.Title}'");

        Assert.That(
            doc.IsDocumentReady(TimeSpan.FromSeconds(10)),
            Is.True,
            "Word opened a window but no document surface to type into.");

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

        Evidence.Step($"Type '{TypedPrefix}' into the Word document as keystrokes", () =>
        {
            // The Prediction window activated itself when it opened; typing would otherwise go to it.
            doc.FocusDocumentSurface();
            doc.TypeTextWithKeystrokes(TypedPrefix);
        });

        var suggestions = Evidence.Step("Read the suggestions from the Prediction panel", () =>
        {
            var predicted = panel.WaitForSuggestions(SuggestionTimeout);
            TestContext.WriteLine($"Suggestions offered: {panel.GetSuggestionSnapshot()}");
            return predicted;
        });

        Evidence.AttachScreensWithElement(wordWindow, "Prediction panel beside the Word document");

        Assert.That(
            suggestions, Is.Not.Empty,
            $"The Prediction panel offered no words after typing '{TypedPrefix}'. "
            + "The panel pads its list with blank entries, so an empty result here means the engine "
            + "predicted nothing — check that the keystrokes reached Word and that a prediction word "
            + "bank is in use in the staged settings profile.");

        var completions = suggestions
            .Where(s => s.Word.StartsWith(TypedPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(
            completions, Is.Not.Empty,
            $"The Prediction panel offered {suggestions.Count} word(s) but none of them completes "
            + $"'{TypedPrefix}': {panel.GetSuggestionSnapshot()}");

        var target = completions.FirstOrDefault(
                         s => string.Equals(s.Word, PreferredWord, StringComparison.OrdinalIgnoreCase))
                     ?? completions[0];

        Evidence.Note($"Chose suggestion {target} out of {suggestions.Count} offered");

        Evidence.Step($"Accept '{target.Word}' by {mechanismDescription}", () =>
            acceptSuggestion(doc, panel, target));

        var documentText = Evidence.Step("Read the document text back from Word", () =>
        {
            var inserted = doc.WaitUntilDocumentContains(target.Word, InsertionTimeout);
            var text = doc.GetDocumentText();

            Assert.That(
                inserted, Is.True,
                $"Read&Write did not insert '{target.Word}' into the Word document within "
                + $"{InsertionTimeout.TotalSeconds:0}s. Document text: '{text}'.");

            return text;
        });

        Evidence.AttachScreensWithElement(wordWindow, "Word document after the word was inserted");

        TestContext.WriteLine($"Typed prefix   : '{TypedPrefix}'");
        TestContext.WriteLine($"Word chosen    : '{target.Word}' ({target.FunctionKey})");
        TestContext.WriteLine($"Document text  : '{documentText}'");

        // Read&Write replaces the typed fragment rather than appending to it, and appends a trailing
        // space when Prediction/optInsertSpaceAfterPred is on. The document started empty, so the
        // completed word must be the first thing in it — that is what proves the fragment was
        // replaced instead of leaving "automaautomation" behind.
        Assert.That(
            documentText.TrimStart(), Does.StartWith(target.Word).IgnoreCase,
            $"'{target.Word}' reached the document but the typed fragment '{TypedPrefix}' was not "
            + $"replaced. Document text: '{documentText}'.");
    }
}
