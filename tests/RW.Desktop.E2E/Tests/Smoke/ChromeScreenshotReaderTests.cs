using System.Drawing;
using Allure.Net.Commons;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies Read&amp;Write's Screenshot Reader over a Google Chrome web page: the toolbar button
/// puts a selection overlay up, a dragged rectangle over the page text is accepted, and the
/// recognised text is shown back in Read&amp;Write's own window while it is read aloud.
/// </summary>
/// <remarks>
/// <para>
/// The page is served from <see cref="LocalhostTestPageServer"/> rather than a public site, so the
/// passage under test cannot change underneath the assertion. The capture itself travels through
/// the same raw-mouse overlay and ABBYY recognition as <see cref="WordScreenshotReaderTests"/>:
/// Screenshot Reader photographs the screen, so the rectangle is drawn with real mouse input and
/// the one claim that is about pixels — that the selection overlay was actually drawn over the
/// page — is settled by AI Eyes.
/// </para>
/// <para>
/// <strong>The result window only exists because Read&amp;Write speaks.</strong> It is created
/// lazily by the first speech highlight event, so this scenario needs a voice visible to a 32-bit
/// process and an audio output device exactly as <see cref="WordScreenshotReaderTests"/> does, and
/// it makes audible sound. Recognition itself is ABBYY's engine, shipped in <c>Data\FREngine.dll</c>
/// with the Read&amp;Write build under test.
/// </para>
/// </remarks>
public sealed class ChromeScreenshotReaderTests : RwSharedReadAndWriteTestBase
{
    /// <summary>
    /// Text to capture. Short, so speech reaches the end quickly, and made of ordinary words so a
    /// recognition slip on one of them does not make the evidence unreadable.
    /// </summary>
    private const string Passage = "Screenshot Reader captures the text inside the selected area.";

    /// <summary>
    /// The part of the passage the vision check is asked to read back: the beginning, because the
    /// captured-image window is only as tall as one line and its close button covers the end.
    /// </summary>
    private const string PassageStart = "Screenshot Reader captures the text inside";

    /// <summary>Heading on the test page, used to confirm the page loaded.</summary>
    private const string PageHeading = "Read&Write Screenshot Reader Test";

    /// <summary>
    /// Pixels added around the text before the rectangle is dragged, so the marquee has a little
    /// quiet space around the line rather than sitting hard against the glyphs.
    /// </summary>
    private const int CaptureMargin = 20;

    private const string MarqueeFrameFileName = "chrome_screenshot_reader_marquee.png";
    private const string CapturedTextFrameFileName = "chrome_screenshot_reader_captured_text.png";

    private static readonly TimeSpan OverlayTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PageLoadTimeout = TimeSpan.FromSeconds(30);

    private HashSet<IntPtr>? _windowsBeforeCapture;

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        EnsureNoStaleChrome();
    }

    [TearDown]
    public void DismissScreenshotReaderSurfaces()
    {
        try
        {
            // First, because the overlay covers every monitor and swallows all input:
            // a failure part-way through the drag would otherwise block every test after this one.
            ReadWriteScreenshotReader.DismissSelectionOverlay(SharedReadAndWriteApp);

            if (_windowsBeforeCapture is not null)
            {
                // Any window the capture left behind, not only the one the test got as far as tracking:
                // it is topmost, so one left over sits on top of every test that follows.
                var leftover = ReadWriteScreenshotReader.WaitForCapturedImageWindow(
                    SharedReadAndWriteApp,
                    _windowsBeforeCapture,
                    TimeSpan.FromSeconds(2));

                if (leftover is not null)
                {
                    ReadWriteScreenshotReader.CloseCapturedImageWindow(
                        leftover.Handle,
                        TimeSpan.FromSeconds(5));
                }
            }
        }
        catch (Exception ex)
        {
            TestContext.WriteLine(
                $"[RW_E2E] Best-effort Screenshot Reader cleanup failed: {ex.Message}");
        }
        finally
        {
            _windowsBeforeCapture = null;
        }

        // Normal mode: close Chrome so it does not leak into the next test.
        // Fast mode: deliberately leave Chrome running.
        if (!RwConfiguration.IsFastRunMode)
            CloseChromeBestEffort();
    }

    /// <summary>
    /// Closes Chrome and any child processes it spawned. Best-effort: a failure here must not fail
    /// the test, only the next test's setup (which re-kills stale Chrome) would be affected.
    /// </summary>
    private static void CloseChromeBestEffort()
    {
        try
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName("chrome"))
            {
                try { process.CloseMainWindow(); } catch { /* best-effort */ }
            }

            Thread.Sleep(2000);

            foreach (var process in System.Diagnostics.Process.GetProcessesByName("chrome"))
            {
                try { process.Kill(); } catch { /* best-effort */ }
            }
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[RW_E2E] Best-effort Chrome cleanup failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Attaches an already-created screenshot file to Allure. The <see cref="Evidence"/> helpers only
    /// capture fresh element/window screenshots, but the frames this test needs (the marquee, the
    /// captured-image window) are captured at a specific moment and reused, so the exact file is
    /// attached directly.
    /// </summary>
    private static void AttachFrame(string? imagePath, string name)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return;

        try
        {
            AllureApi.AddAttachment(name, "image/png", imagePath);
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[Allure] Could not attach screenshot '{name}': {ex.Message}");
        }
    }

    [Test]
    public async Task Chrome_ScreenshotReader_CapturesPageText_AndReadsItBack()
    {
        var pageServer = new LocalhostTestPageServer(BuildHtmlPage());
        TestContext.WriteLine($"Localhost test page server started at: {pageServer.BaseUrl}");

        try
        {
            var chromeWindow = Evidence.Step("Launch Google Chrome and wait for the main window", () =>
            {
                var chromeApp = Apps.LaunchChrome();
                return chromeApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
                    ?? throw new InvalidOperationException(
                        "Chrome main window not found within the timeout. " +
                        "Ensure Chrome is installed and the agent has an interactive desktop session.");
            });

            var browser = new ChromeBrowser(chromeWindow);
            TestContext.WriteLine($"Chrome window ready: '{chromeWindow.Title}'");

            // Give the RW Desktop Support extension time to establish its Native Messaging connection to RW.
            TestContext.WriteLine("Waiting for RW extension to connect to RW app...");
            System.Threading.Thread.Sleep(1000);

            var heading = Evidence.Step($"Navigate to the localhost test page ({pageServer.BaseUrl})", () =>
            {
                var landmark = browser.NavigateAndWaitFor(pageServer.BaseUrl, PageHeading, PageLoadTimeout);
                Assert.That(
                    landmark, Is.Not.Null,
                    $"Heading '{PageHeading}' was not found after navigating to '{pageServer.BaseUrl}'. "
                    + "Check that the page loaded successfully and the RW Desktop Support extension is active in Chrome.");
                return landmark;
            });

            // Reload forces the extension to re-inject its content scripts into the page.
            Evidence.Step("Reload page to ensure RW extension content scripts are active", () =>
            {
                var reloaded = browser.ReloadAndWaitFor(PageHeading, PageLoadTimeout);
                Assert.That(
                    reloaded, Is.Not.Null,
                    $"Heading '{PageHeading}' was not found after reload. "
                    + "Check that the page loaded successfully and the RW Desktop Support extension is active in Chrome.");
            });

            // Attach the toolbar before the final Chrome focus. GetReadAndWriteToolbar foregrounds
            // the Read&Write window, which can make the app bar re-dock and shift the page; doing it
            // after measuring would leave the rectangle pointing at where the text used to be.
            // Resolved before the overlay exists, and deliberately not again afterwards: window
            // resolution picks the largest window of the process, and the overlay is the whole desktop.
            var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);

            // Chrome has to be in front *before* the passage is measured. Screenshot Reader
            // photographs the screen as it is when the button is clicked, so the page must be
            // foreground when its text is located.
            var captureRegion = Evidence.Step("Bring Chrome to the front and locate the passage on screen", () =>
            {
                browser.FocusPage();

                var region = browser.TryGetTextScreenRegion(Passage, TimeSpan.FromSeconds(15));
                TestContext.WriteLine($"Passage occupies {region?.ToString() ?? "<not found>"} on screen.");
                return region;
            });

            Assert.That(
                captureRegion, Is.Not.Null,
                "Chrome's TextPattern could not report where the passage is drawn, so there is "
                + "nowhere to aim the capture rectangle. The passage is on the page — this is about "
                + "layout, not content.");

            var targetRegion = Rectangle.Inflate(captureRegion!.Value, CaptureMargin, CaptureMargin);

            // Taken before the click: the toolbar's own window is one of these, and the overlay and
            // the result window both have to be told apart from it afterwards.
            var windowsBeforeCapture = ReadWriteScreenshotReader.SnapshotWindowHandles(SharedReadAndWriteApp);
            _windowsBeforeCapture = windowsBeforeCapture;

            // Nothing between the measurement above and this click may move Chrome.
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
                        // The overlay is on top of Chrome, so photographing Chrome's rectangle catches
                        // the marquee over the page without also photographing the rest of the desktop.
                        // Attach that exact frame: a fresh chromeWindow capture here would be taken
                        // after the marquee has already been painted over.
                        marqueeFramePath = AiEyes.CaptureRegionOnly(chromeWindow.BoundingRectangle, MarqueeFrameFileName);
                        AttachFrame(marqueeFramePath, "Screenshot Reader selection overlay over the Chrome page");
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

            // The overlay has already closed by here, so the capture itself was accepted and this is
            // the recognition step. Read&Write swallows a failure there whole: OCR.ConvertBitmap
            // returns null on any exception and AnalyseScreen returns without raising its text event,
            // so nothing appears at all and nothing is reported. A capture that merely found no text
            // is a different thing and still opens the window, reading "No words found".
            Assert.That(
                capturedImageWindow, Is.Not.Null,
                $"Read&Write opened no window on the capture within {RwConfiguration.ScreenshotOcrTimeout.TotalSeconds:0}s, "
                + "so recognition produced nothing — the capture rectangle was accepted, because the "
                + "selection overlay closed. Read&Write traces the reason with Trace.WriteLine and "
                + "nowhere else, so capture it with DebugView to see it. Audio is only a candidate if "
                + "ChromeSpeechHighlightTests fails in the same run, because this window is created by "
                + "the first speech highlight event.");

            TestContext.WriteLine($"Captured-image window: {capturedImageWindow}; capture was {targetRegion}.");

            // The result window is created by the first speech highlight event. Capture it while
            // speech is active; the spoken-word highlight disappears when reading finishes.
            if (!ReadWriteScreenshotReader.WaitUntilCapturedImagePainted(capturedImageWindow!))
                TestContext.WriteLine("The captured-image window still showed no picture; photographing it anyway.");

            var capturedTextFramePath = AiEyes.CaptureRegionOnly(capturedImageWindow!.Bounds, CapturedTextFrameFileName);
            AttachFrame(capturedTextFramePath, "Read&Write reading the captured text");

            // Wait for speech to complete before closing the window. Closing it mid-speech
            // interrupts the reading. The Play button returns to black when speech finishes.
            Evidence.Step("Wait for speech to complete", () =>
            {
                Assert.That(
                    toolbar.WaitUntilPlayIsBlack(RwConfiguration.SpeechTimeout), Is.True,
                    $"Play did not return to black within {RwConfiguration.SpeechTimeout.TotalSeconds:0}s "
                    + "after Screenshot Reader opened the captured-image window.");
            });

            Evidence.Step("Close the captured-image window and confirm it is gone", () =>
                Assert.That(
                    ReadWriteScreenshotReader.CloseCapturedImageWindow(capturedImageWindow.Handle), Is.True,
                    "The captured-image window did not close. It is topmost, so one left behind sits over "
                    + "every test that follows."));

            // Screenshot Reader photographs the screen; it has no business writing to the page it
            // photographed, so the passage must still be on the page exactly as it was.
            var passageStillPresent = browser.WaitForElementByName(Passage, TimeSpan.FromSeconds(5)) is not null;
            Assert.That(
                passageStillPresent, Is.True,
                "The passage is no longer on the Chrome page after Screenshot Reader ran over it.");

            // Everything above proves the windows came and went in the right order. These two are the
            // only assertions that judge what was actually drawn, which is all Screenshot Reader
            // produces — there is no text, state or property behind either picture.
            Assert.That(
                marqueeFramePath, Is.Not.Null,
                "No frame was captured while the capture rectangle was held, so there is nothing to show "
                + "the vision check.");

            await Evidence.StepAsync(
                "Ask AI Eyes whether the Screenshot Reader selection overlay was drawn over the page",
                () => AiEyes.CheckCapturedAsync(
                    marqueeFramePath!,
                    // Keyed on the outline rather than on the dimming: the overlay washes the area
                    // outside the rectangle with only 23% white, which is too slight to ask about.
                    "This is a Google Chrome browser window showing a web page. Answer Yes only if a "
                    + "thin pink or magenta rectangle is drawn around a line of text on the page, the "
                    + "way a screen-capture tool outlines the area being selected. Answer No if there "
                    + "is no such rectangle, or if it is drawn somewhere other than around text on the "
                    + "page. Begin your answer with Yes or No.",
                    "Yes",
                    temperature: 0,
                    imageDetail: "high"));

            // The recognised words are the proof the capture was read rather than merely taken: a
            // capture that recognises nothing still opens this window, showing "No words found".
            await Evidence.StepAsync(
                "Ask AI Eyes whether the captured text was recognised and is being read",
                () => AiEyes.CheckCapturedAsync(
                    capturedTextFramePath,
                    // The first word may be highlighted blue with yellow text; count it as readable.
                    // The close button covers the end, so check only the visible start of the passage.
                    "This is a small window showing captured text. Answer Yes if the readable text "
                    + $"contains the words \"{PassageStart}\" in that order. The first word "
                    + "Screenshot may have yellow letters on a blue speech-highlight background; "
                    + "it is still readable text and must count. Ignore the close button covering "
                    + "the end of the line. Answer No only if this phrase is absent or the window "
                    + "says no words were found. Begin with Yes or No.",
                    "Yes",
                    temperature: 0,
                    imageDetail: "high"));
        }
        finally
        {
            pageServer.Dispose();
        }
    }

    /// <summary>
    /// Builds the minimal deterministic HTML page: a heading and a single paragraph holding
    /// <see cref="Passage"/> and nothing else. The large type keeps the line wide enough to select
    /// reliably by mouse, and the top margin keeps it clear of the browser chrome.
    /// </summary>
    private static string BuildHtmlPage()
    {
        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8" />
                <title>Read&amp;Write Screenshot Reader Test Page</title>
            </head>
            <body style="text-align: center;">
                <h1>Read&amp;Write Screenshot Reader Test</h1>
                <p id="capture-passage" style="font-size: 28px; margin-top: 120px; white-space: nowrap;">{{Passage}}</p>
            </body>
            </html>
            """;
    }
}
