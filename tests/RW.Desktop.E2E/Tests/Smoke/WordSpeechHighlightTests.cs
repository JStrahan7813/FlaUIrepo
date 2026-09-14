using System.Diagnostics;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies that Read&amp;Write reads a Microsoft Word document aloud with two-color tracking:
/// the sentence being read carries a highlight color, the word being spoken is selected inside it,
/// the tracking advances through the text, and stopping speech restores the document.
/// </summary>
/// <remarks>
/// <para>
/// Read&amp;Write has <strong>no highlighting overlay</strong> in Word — it tracks by changing the
/// document itself (sentence highlight color, plus the spoken word as the Word system selection),
/// which is why every assertion here goes through Word COM rather than looking for a UI Automation
/// element.
/// </para>
/// <para>
/// The toolbar side offers less than it appears to: Stop is never disabled, and the Play button's
/// playing appearance is a WPF property with no <c>TogglePattern</c>. Play being <em>disabled while
/// paused</em> is the only playback state Read&amp;Write publishes, which is what the pause step
/// asserts. Full mechanism: <c>docs/selectors.md</c>.
/// </para>
/// </remarks>
public sealed class WordSpeechHighlightTests : RwSharedReadAndWriteTestBase
{
    /// <summary>
    /// Text to be read. Several plain sentences, because tracking is per sentence
    /// (<c>Speech/SelectionType</c> is <c>1</c> = sentence in every shipped profile) and the
    /// document has to keep speaking long enough to be sampled more than once.
    /// </summary>
    private const string Passage =
        FirstSentence + " "
        + "Read and Write reads this sentence aloud while highlighting it. "
        + "The highlight moves from one word to the next as the voice speaks.";

    /// <summary>
    /// The sentence the vision check is asked about. Speech is still inside it while the frames are
    /// taken, and unlike the word being spoken it stays put long enough to name in a prompt.
    /// </summary>
    private const string FirstSentence = "The quick brown fox jumps over the lazy dog.";

    /// <summary>First few words, used to confirm the text reached the document before Play.</summary>
    private const string PassageOpening = "The quick brown fox";

    /// <summary>Distinct tracked words required, and the number of in-flight screenshots taken.</summary>
    private const int RequiredTrackedWords = 3;

    private const string VisionCheckFrameFileName = "word_speech_highlight_ai_eyes.png";

    /// <summary>
    /// <see cref="Passage"/> with whitespace collapsed the same way text read back out of Word is,
    /// so the two are comparable.
    /// </summary>
    private static readonly string NormalizedPassage = WordDocument.NormalizeText(Passage);

    private static readonly TimeSpan TransportLookupTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PlaybackStateTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan HighlightResetTimeout = TimeSpan.FromSeconds(20);

    private ReadWriteToolbar? _toolbar;

    [SetUp]
    public void KillStaleWordProcesses()
    {
        // Word COM binds to the registered active instance, so a stale WINWORD would answer instead.
        foreach (var p in Process.GetProcessesByName("WINWORD"))
        {
            try { p.Kill(); } catch { /* best-effort */ }
        }
    }

    [TearDown]
    public void StopSpeechIfStillPlaying()
    {
        // A failure mid-passage otherwise leaves Read&Write talking until the next test kills it.
        try
        {
            _toolbar?.ClickStop(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[RW_E2E] Best-effort Stop during teardown failed: {ex.Message}");
        }
        finally
        {
            _toolbar = null;
        }
    }

    [Test]
    public async Task Word_PlaySpeech_HighlightsSentenceAndTracksSpokenWord()
    {
        var speechProfile = Evidence.Step("Read the staged speech-highlighting settings", () =>
        {
            var profile = RwSpeechProfile.TryRead()
                ?? throw new InvalidOperationException(
                    "Could not read the staged settings profile at "
                    + $"{RwConfiguration.ReadAndWriteUserSettingsPath}. Speech highlighting is configured entirely "
                    + "from that file; stage a profile with copy-locale-profile-to-appdata.ps1 first.");

            TestContext.WriteLine($"Staged speech settings: {profile}");
            return profile;
        });

        // Everything below depends on Read&Write highlighting in the document, not its own window.
        Assert.That(
            speechProfile.HighlightsInDocument, Is.True,
            $"Speech/HighlightingMethod is {speechProfile.HighlightingMethod} in "
            + $"{RwConfiguration.ReadAndWriteUserSettingsPath}, so Read&Write will not highlight inside the Word "
            + $"document at all. This scenario needs {RwSpeechProfile.InDocumentHighlightingMethod} "
            + "(\"Document\"), which is the default in every shipped profile.");

        var expectedHighlightColor = speechProfile.ExpectedHighlightColorIndex;
        Assert.That(
            expectedHighlightColor, Is.Not.Null,
            $"Speech/HighlightingBackColour is '{speechProfile.BackColor}', which maps to no Word "
            + "highlight color. 'None' means the profile has the sentence highlight switched off, "
            + $"so this scenario cannot pass; any other value is one {nameof(RwSpeechProfile)} does "
            + "not know yet.");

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

        // Before the document is prepared: resolving the toolbar foregrounds Read&Write, and it
        // reads whichever window is foreground when Play is invoked.
        var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);
        _toolbar = toolbar;

        // Only Stop: the exam profile removes it while leaving Play and Pause, and finding that
        // out after speech starts would strand Read&Write reading aloud.
        Evidence.Step("Confirm the Stop transport control is on the toolbar", () =>
            Assert.That(
                toolbar.TryGetStopButton(TransportLookupTimeout), Is.Not.Null,
                "Stop button not found — check AppBar/FeatureItem[@FeatureName='Stop']/@FeatureStatus "
                + "in the staged settings profile."));

        Evidence.Step("Type the passage into the Word document", () => doc.TypeText(Passage));

        Assert.That(
            doc.WaitUntilDocumentContains(PassageOpening, TimeSpan.FromSeconds(15)), Is.True,
            $"The passage did not reach the Word document. Document text: '{doc.GetDocumentText()}'.");

        var baseline = Evidence.Step("Move the caret to the start and record the baseline state", () =>
        {
            doc.MoveCaretToStart();

            var state = (Highlight: doc.TryReadSpeechHighlight(), Selection: doc.TryGetSelectionSnapshot());
            TestContext.WriteLine($"Baseline: highlight={state.Highlight?.ToString() ?? "none"}, "
                                  + $"selection={state.Selection?.ToString() ?? "unreadable"}");
            return state;
        });

        // Otherwise a document that arrived highlighted would satisfy the tracking assertions.
        Assert.That(
            baseline.Highlight, Is.Null,
            "The freshly typed document already carries highlighting, so this test cannot tell "
            + $"Read&Write's tracking apart from what was there first: {baseline.Highlight}.");

        Assert.That(
            baseline.Selection?.IsCollapsed, Is.True,
            $"The caret was not collapsed at the start of the document: {baseline.Selection}.");

        Evidence.Step("Click Play on the Read&Write toolbar", () => toolbar.ClickPlay());

        // The frame the vision check is asked about, retaken on each tracked word so the last one
        // is used: by then the sentence highlight has certainly been applied.
        string? visionFramePath = null;

        var observation = Evidence.Step("Follow the two-color tracking through the document", () =>
        {
            // One frame per word: a capture after the loop would show whatever speech had drifted
            // to, and several frames show the highlight actually moving.
            var result = doc.ObserveSpeechTracking(
                RequiredTrackedWords,
                RwConfiguration.SpeechTimeout,
                onWordTracked: word =>
                {
                    // Before the Allure evidence below, which captures every screen and writes a
                    // file: a word holds the selection for only a few hundred milliseconds, so
                    // anything queued ahead of this capture shows the next word instead.
                    // The model is asked after Stop — a request from here would be slower still.
                    visionFramePath = AiEyes.CaptureOnly(wordWindow, VisionCheckFrameFileName);

                    Evidence.AttachScreensWithElement(wordWindow, $"Highlighting while speaking '{word}'");
                });

            TestContext.WriteLine($"Tracking observation: {result}");
            return result;
        });

        Assert.That(
            observation.SpokenWords, Is.Not.Empty,
            $"No speech tracking within {RwConfiguration.SpeechTimeout.TotalSeconds:0}s of Play: the Word "
            + "selection never moved off the caret. Usually the agent has no audio output device, or no "
            + $"voice Read&Write can use. Document state: {doc.GetSpeechHighlightSnapshot()}.");

        var highlight = observation.FirstCoherentHighlight;

        Assert.That(
            highlight, Is.Not.Null,
            $"Read&Write tracked {observation.SpokenWords.Count} word(s) "
            + $"({string.Join(", ", observation.SpokenWords)}) but the sentence highlight and the "
            + "spoken word were never seen together, so only one of the two tracking layers is "
            + $"working. Document state: {doc.GetSpeechHighlightSnapshot()}.");

        // Layer one: the sentence being read, in the profile's configured color.
        Assert.That(
            highlight!.ColorIndex, Is.EqualTo(expectedHighlightColor!.Value),
            $"The sentence being read is highlighted in Word color index {highlight.ColorIndex}, "
            + $"but Speech/HighlightingBackColour is '{speechProfile.BackColor}', which is color "
            + $"index {expectedHighlightColor.Value}. Note that Read&Write's newer document "
            + "handler hard-codes yellow for the sentence background, so a non-yellow profile "
            + "setting failing here means the setting is not being honoured rather than that "
            + "tracking is broken.");

        Assert.That(
            NormalizedPassage, Does.Contain(highlight.Text).IgnoreCase,
            $"The highlighted text '{highlight.Text}' is not part of the passage that was typed, "
            + "so the highlight is not tracking this document's content.");

        // Layer two: the spoken word, selected inside that sentence.
        Assert.That(
            highlight.SelectionInsideHighlight, Is.True,
            $"The spoken word {highlight.Selection} is not inside the highlighted sentence "
            + $"[{highlight.Start}..{highlight.End}].");

        // Movement: one word could be a static selection left by something else.
        Assert.That(
            observation.SpokenWords, Has.Count.GreaterThanOrEqualTo(RequiredTrackedWords),
            $"The highlight was seen on {observation.SpokenWords.Count} distinct word(s) over "
            + $"{observation.SelectionSightings} sighting(s), so it appeared but never moved.");

        Assert.That(
            observation.SpokenWords.Where(w => !NormalizedPassage.Contains(w, StringComparison.OrdinalIgnoreCase)),
            Is.Empty,
            "Read&Write tracked words that are not in the passage, so it is reading something "
            + $"other than this document: {string.Join(", ", observation.SpokenWords)}.");

        Evidence.Step("Pause speech and confirm Read&Write reports a paused playback state", () =>
        {
            toolbar.ClickPause();

            Assert.That(
                toolbar.WaitUntilPlayEnabled(false, PlaybackStateTimeout), Is.True,
                "Read&Write did not disable the Play button after Pause was clicked. That is the only "
                + "playback state it publishes to UI Automation, and it only does so when speech was "
                + "genuinely in progress — so this failing means the Pause did not reach a speaking "
                + "engine.");
        });

        Evidence.Step("Stop speech and confirm the document is restored", () =>
        {
            toolbar.ClickStop();

            Assert.That(
                doc.WaitUntilSpeechHighlightingCleared(HighlightResetTimeout), Is.True,
                $"Read&Write did not clear its tracking from the Word document within "
                + $"{HighlightResetTimeout.TotalSeconds:0}s of Stop. Both layers have to go: no "
                + "highlight color anywhere in the document, and the selection collapsed to a "
                + $"caret. Document state: {doc.GetSpeechHighlightSnapshot()}.");

            Assert.That(
                toolbar.WaitUntilPlayEnabled(true, PlaybackStateTimeout), Is.True,
                "Read&Write left the Play button disabled after Stop, so the toolbar is stuck in the "
                + "paused state.");
        });

        Evidence.AttachScreensWithElement(wordWindow, "Word document after speech was stopped");

        // Tracking is real Word formatting, so a regression could damage the text as easily as the colors.
        Assert.That(
            WordDocument.NormalizeText(doc.GetDocumentText()), Does.Contain(NormalizedPassage).IgnoreCase,
            "The passage no longer reads back intact after Read&Write finished with the document.");

        // Everything above reads the document through Word COM, which proves the formatting is
        // there but not that a reader would see it. This is the one assertion in the scenario that
        // judges the pixels, on the mid-speech frame captured above. Last, and after Stop, because
        // the request takes seconds and nothing else may wait on it.
        Assert.That(
            visionFramePath, Is.Not.Null,
            "No frame was captured while speech was tracking, so there is nothing to show the vision check.");

        var highlightColorName = speechProfile.BackColor.ToLowerInvariant();

        // The question names the sentence but not the word: which word is being spoken changes
        // every few hundred milliseconds, so no frame can be pinned to one without stopping speech.
        // "Exactly one word marked inside the highlighted sentence" is the two-color effect a
        // reader sees, and the COM assertions above already pin down which word it was.
        await Evidence.StepAsync(
            "Ask AI Eyes whether the captured frame shows both tracking layers",
            () => AiEyes.CheckCapturedAsync(
                visionFramePath!,
                "This is a Microsoft Word document that is being read aloud. Answer Yes only if both of "
                + $"these are true: the sentence \"{FirstSentence}\" has a {highlightColorName} highlight "
                + "behind it, and exactly one word inside that sentence is shaded in a different color "
                + "from the rest of the sentence, the way selected text is. Otherwise answer No and "
                + "describe what you see instead. Begin your answer with Yes or No.",
                "Yes",
                temperature: 0,
                imageDetail: "high"));
    }
}
