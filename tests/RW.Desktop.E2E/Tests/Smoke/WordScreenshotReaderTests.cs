using System.Drawing;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies Read&amp;Write's Screenshot Reader over a Microsoft Word document: the toolbar button
/// puts a selection overlay up, a dragged rectangle over the document text is accepted, the
/// recognised text is shown back in Read&amp;Write's own window while it is read aloud, and closing
/// that window leaves the desktop and the document as they were.
/// </summary>
/// <remarks>
/// <para>
/// None of this is reachable through UI Automation properties. The overlay reads raw mouse
/// messages, the marquee is painted straight onto it, and the result window is a picture of the
/// crop — so the capture rectangle is drawn with real mouse input and the two claims that are about
/// pixels are settled by AI Eyes.
/// </para>
/// <para>
/// <strong>The result window only exists because Read&amp;Write speaks.</strong> It is created
/// lazily by the first speech highlight event, so this scenario needs a voice visible to a 32-bit
/// process and an audio output device exactly as <see cref="WordSpeechHighlightTests"/> does, and it
/// makes audible sound. Recognition itself is ABBYY's engine, shipped in <c>Data\FREngine.dll</c>
/// with the Read&amp;Write build under test.
/// </para>
/// </remarks>
public sealed class WordScreenshotReaderTests : RwSharedReadAndWriteTestBase
{
    /// <summary>
    /// Text to capture. Short, so speech reaches the end quickly, and made of ordinary words so a
    /// recognition slip on one of them does not make the evidence unreadable.
    /// </summary>
    private const string Passage = "Screenshot Reader captures the text inside the selected area.";

    // The captured-image window is only as tall as one line, and its close button sits over the
    // right-hand end, so the last word or two is never legible. Vision checks read this much.
    private const string PassageStart = "Screenshot Reader captures the text inside";

    /// <summary>
    /// Pixels added around the text before the rectangle is dragged, so the marquee has a little
    /// quiet space around the line rather than sitting hard against the glyphs.
    /// </summary>
    private const int CaptureMargin = 10;

    private const string MarqueeFrameFileName = "word_screenshot_reader_marquee.png";
    private const string CapturedTextFrameFileName = "word_screenshot_reader_captured_text.png";

    private static readonly TimeSpan OverlayTimeout = TimeSpan.FromSeconds(20);

    private HashSet<IntPtr>? _windowsBeforeCapture;

    [SetUp]
    public void KillStaleWordProcesses()
    {
        // Word COM binds to the registered active instance, so a stale WINWORD would answer instead.
        EnsureNoStaleWord();
    }

    [TearDown]
    public void DismissScreenshotReaderSurfaces()
    {
        try
        {
            // First, because the overlay covers every monitor and swallows all input: a failure
            // part-way through the drag would otherwise block every test after this one.
            ReadWriteScreenshotReader.DismissSelectionOverlay(SharedReadAndWriteApp);

            if (_windowsBeforeCapture is null)
                return;

            // Any window the capture left behind, not only the one the test got as far as tracking:
            // it is topmost, so one left over sits on top of every test that follows. Closing it is
            // also what stops Read&Write reading the capture aloud.
            var leftover = ReadWriteScreenshotReader.WaitForCapturedImageWindow(
                SharedReadAndWriteApp, _windowsBeforeCapture, TimeSpan.FromSeconds(2));

            if (leftover is not null)
                ReadWriteScreenshotReader.CloseCapturedImageWindow(leftover.Handle, TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[RW_E2E] Best-effort Screenshot Reader cleanup failed: {ex.Message}");
        }
        finally
        {
            _windowsBeforeCapture = null;
        }
    }

    [Test]
    public async Task Word_ScreenshotReader_CapturesDocumentText_AndReadsItBack()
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

        // Resolved before the overlay exists, and deliberately not again afterwards: window
        // resolution picks the largest window of the process, and the overlay is the whole desktop.
        var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);

        Evidence.Step("Type the passage into the Word document", () => doc.TypeText(Passage));

        Assert.That(
            doc.WaitUntilDocumentContains(Passage, TimeSpan.FromSeconds(15)), Is.True,
            $"The passage did not reach the Word document. Document text: '{doc.GetDocumentText()}'.");

        // Word has to be in front *before* the passage is measured. Screenshot Reader photographs
        // the screen as it is when the button is clicked, and bringing Word forward can make the
        // Read&Write app bar re-dock, which shifts Word's client area — so focusing after measuring
        // leaves the rectangle pointing at where the text used to be.
        var captureRegion = Evidence.Step("Bring Word to the front and locate the passage on screen", () =>
        {
            doc.FocusDocumentSurface();

            var region = doc.TryGetTextScreenRegion(Passage, TimeSpan.FromSeconds(15));
            TestContext.WriteLine($"Passage occupies {region?.ToString() ?? "<not found>"} on screen.");
            return region;
        });

        Assert.That(
            captureRegion, Is.Not.Null,
            "Word's TextPattern could not report where the passage is drawn, so there is nowhere to "
            + "aim the capture rectangle. The passage is in the document — this is about layout, not "
            + "content.");

        var targetRegion = Rectangle.Inflate(captureRegion!.Value, CaptureMargin, CaptureMargin);

        // Taken before the click: the toolbar's own window is one of these, and the overlay and the
        // result window both have to be told apart from it afterwards.
        var windowsBeforeCapture = ReadWriteScreenshotReader.SnapshotWindowHandles(SharedReadAndWriteApp);
        _windowsBeforeCapture = windowsBeforeCapture;

        // Nothing between the measurement above and this click may move Word.
        Evidence.Step("Click Screenshot Reader on the Read&Write toolbar", () =>
            toolbar.ClickScreenshotReader());

        Evidence.Step("Confirm Read&Write entered selection mode", () =>
        {
            var overlay = ReadWriteScreenshotReader.WaitForSelectionOverlay(
                SharedReadAndWriteApp, OverlayTimeout);

            Assert.That(
                overlay, Is.Not.Null,
                "Read&Write did not enter selection mode: no window captioned "
                + $"\"{ReadWriteScreenshotReader.SelectionOverlayWindowCaption}\" appeared within "
                + $"{OverlayTimeout.TotalSeconds:0}s of the click. Read&Write windows on screen: "
                + $"{ReadWriteScreenshotReader.DescribeWindows(SharedReadAndWriteApp)}. A message box "
                + "in that list means Screenshot Reader gave up before opening — it does that when "
                + "Check It is switched on. Only the toolbar in that list means the click never "
                + "reached the feature at all.");

            TestContext.WriteLine($"Selection overlay: {overlay}.");
        });

        // The frame the first vision check is asked about. The marquee exists only while the mouse
        // button is down, so it is photographed from inside the drag; the model is asked at the end,
        // because a request takes seconds and nothing may wait on it here.
        string? marqueeFramePath = null;

        Evidence.Step("Drag a capture rectangle over the passage", () =>
            ReadWriteScreenshotReader.DragCaptureRegion(
                targetRegion,
                whileButtonHeld: () =>
                {
                    // The overlay is on top of Word, so photographing Word's rectangle catches the
                    // marquee over the document without also photographing the rest of the desktop.
                    marqueeFramePath = AiEyes.CaptureRegionOnly(wordWindow.BoundingRectangle, MarqueeFrameFileName);
                    Evidence.AttachElement(wordWindow, "Capture rectangle drawn over the Word document");
                }));

        Assert.That(
            ReadWriteScreenshotReader.WaitUntilSelectionOverlayClosed(
                SharedReadAndWriteApp, OverlayTimeout), Is.True,
            "Read&Write did not accept the capture rectangle: the selection overlay was still up "
            + $"{OverlayTimeout.TotalSeconds:0}s after the mouse was released. A rectangle with no "
            + "width or height is ignored, and Escape cancels — neither happened here, so the drag "
            + "did not reach the overlay.");

        var capturedImageWindow = Evidence.Step("Wait for Read&Write to recognise the capture", () =>
            ReadWriteScreenshotReader.WaitForCapturedImageWindow(SharedReadAndWriteApp, windowsBeforeCapture));

        // The overlay has already closed by here, so the capture itself was accepted and this is the
        // recognition step. Read&Write swallows a failure there whole: OCR.ConvertBitmap returns null
        // on any exception and AnalyseScreen returns without raising its text event, so nothing
        // appears at all and nothing is reported. A capture that merely found no text is a different
        // thing and still opens the window, reading "No words found".
        Assert.That(
            capturedImageWindow, Is.Not.Null,
            $"Read&Write opened no window on the capture within {RwConfiguration.ScreenshotOcrTimeout.TotalSeconds:0}s, "
            + "so recognition produced nothing — the capture rectangle was accepted, because the "
            + "selection overlay closed. Read&Write traces the reason with Trace.WriteLine and "
            + "nowhere else, so capture it with DebugView to see it. Audio is only a candidate if "
            + "WordSpeechHighlightTests fails in the same run, because this window is created by the "
            + "first speech highlight event.");

        TestContext.WriteLine($"Captured-image window: {capturedImageWindow}; capture was {targetRegion}.");

        // As soon as the picture is drawn, and reused for the vision check at the end: the box marking
        // the spoken word is cleared as soon as speech reaches the end of the recognised text.
        if (!ReadWriteScreenshotReader.WaitUntilCapturedImagePainted(
                capturedImageWindow!, TimeSpan.FromSeconds(5)))
            TestContext.WriteLine("The captured-image window still showed no picture; photographing it anyway.");

        // The Word window region rather than the small result window alone: the evidence has to show
        // the document with the passage and the captured-text window reading it on top of it.
        var capturedTextFramePath = AiEyes.CaptureRegionOnly(wordWindow.BoundingRectangle, CapturedTextFrameFileName);
        Evidence.AttachElement(wordWindow, "Read&Write reading the captured text");

        // Closing the captured-image window stops Read&Write reading, so let the speech run on
        // after the frames above instead of cutting it off a couple of words in.
        Evidence.Step("Let Read&Write keep reading the captured text (2 seconds)", () =>
            Thread.Sleep(TimeSpan.FromSeconds(2)));

        Evidence.Step("Close the captured-image window and confirm it is gone", () =>
            Assert.That(
                ReadWriteScreenshotReader.CloseCapturedImageWindow(capturedImageWindow!.Handle), Is.True,
                "The captured-image window did not close. It is topmost, so one left behind sits over "
                + "every test that follows."));

        // Screenshot Reader photographs the screen; it has no business writing to the document it
        // photographed, and the profile's "append to Word" route is a different destination setting.
        Assert.That(
            WordDocument.NormalizeText(doc.GetDocumentText()),
            Does.Contain(WordDocument.NormalizeText(Passage)).IgnoreCase,
            "The Word document no longer reads back intact after Screenshot Reader ran over it.");

        // Everything above proves the windows came and went in the right order. These two are the
        // only assertions that judge what was actually drawn, which is all Screenshot Reader
        // produces — there is no text, state or property behind either picture.
        Assert.That(
            marqueeFramePath, Is.Not.Null,
            "No frame was captured while the capture rectangle was held, so there is nothing to show "
            + "the vision check.");

        await Evidence.StepAsync(
            "Ask AI Eyes whether the capture rectangle was drawn over the document text",
            () => AiEyes.CheckCapturedAsync(
                marqueeFramePath!,
                // Keyed on the outline rather than on the dimming: the overlay washes the area
                // outside the rectangle with only 23% white, which is too slight to ask about.
                "This is a Microsoft Word window. Answer Yes only if a thin pink or magenta rectangle "
                + "is drawn around a line of text in the document, the way a screen-capture tool "
                + "outlines the area being selected. Answer No if there is no such rectangle, or if "
                + "it is drawn somewhere other than around text in the document. Begin your answer "
                + "with Yes or No.",
                "Yes",
                temperature: 0,
                imageDetail: "high"));

        // The recognised words are the proof the capture was read rather than merely taken: a
        // capture that recognises nothing still opens this window, showing "No words found".
        await Evidence.StepAsync(
            "Ask AI Eyes whether the captured text was recognised and is being read",
            () => AiEyes.CheckCapturedAsync(
                capturedTextFramePath,
                // Asks only for the start of the passage: Read&Write's own close button covers the
                // end of the line, so requiring the whole sentence asks for something not in shot.
                "This is a screenshot of a Microsoft Word window and, on top of it, a small Read&Write "
                + "window containing a picture of one line of "
                + "captured text. Answer Yes only if that small window's picture shows text that begins "
                + $"with \"{PassageStart}\". The right-hand end of the line is covered by a close "
                + "button, so the last word or two is missing — that is expected, and so is a coloured "
                + "box drawn over the word being spoken. Answer No if the small window is absent, if "
                + "it shows different text, if it says that no words were found, or if no text is "
                + "legible. Begin your answer with Yes or No.",
                "Yes",
                temperature: 0,
                imageDetail: "high"));
    }
}
