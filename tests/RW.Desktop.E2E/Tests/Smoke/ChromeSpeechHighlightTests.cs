using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using RW.Desktop.E2E.PageObjects.External;
using RW.Desktop.E2E.PageObjects.Internal;

namespace RW.Desktop.E2E.Tests.Smoke;

/// <summary>
/// Verifies Read&amp;Write speech playback in Google Chrome: Play turns red while speech
/// is active and returns to its idle dark state after either Stop or natural completion.
/// The natural-completion scenario also verifies the visible two-color speech highlight
/// on the Chrome page.
/// </summary>
/// <remarks>
/// <para>
/// Unlike the Word test, Read&amp;Write's dual-color highlight in Chrome is an overlay
/// drawn on top of the browser window — it is not a UIA element inside the web content
/// tree. The test therefore verifies the highlight with an AI vision check on a
/// screenshot of the Chrome window, the same approach used by the Word test for its
/// document highlight.
/// </para>
/// <para>
/// Playback state is determined by the Play button's visual color: <em>black</em> means
/// idle/stopped, <em>red</em> means actively reading. Two independent scenarios are
/// covered: an explicit Stop (red to black) and natural completion (red to black
/// without any transport control).
/// </para>
/// </remarks>
public sealed class ChromeSpeechHighlightTests : RwSharedReadAndWriteTestBase
{

    private static readonly TimeSpan MinimumActivePlaybackDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Text to be read. Several plain sentences, because tracking is per sentence
    /// (<c>Speech/SelectionType</c> is <c>1</c> = sentence in every shipped profile) and the
    /// page has to keep speaking long enough to be sampled more than once.
    /// </summary>
    private const string Passage =
        "The quick brown fox jumps over the lazy dog. "
        + "Read and Write reads this sentence aloud while highlighting it. "
        + "After the final sentence, the button returns to its inactive state.";

    /// <summary>
    /// Heading on the speech test page, used to confirm the page loaded.
    /// </summary>
    private const string PageHeading = "Read&Write Speech Test";

    /// <summary>
    /// The first sentence of <see cref="Passage"/>, named in the AI vision prompt so the model
    /// can confirm the sentence being read is highlighted. Unlike the word being spoken it stays
    /// on screen long enough to name in a prompt.
    /// </summary>
    private const string FirstSentence = "The quick brown fox jumps over the lazy dog.";

    /// <summary>File name for the mid-speech frame the AI vision check is asked about.</summary>
    private const string VisionCheckFrameFileName = "chrome_speech_highlight_ai_eyes.png";

    private static readonly TimeSpan PlaybackStateTimeout = TimeSpan.FromSeconds(15);

    private ReadWriteToolbar? _toolbar;
    private ChromeBrowser? _browser;

    [SetUp]
    public void KillStaleChromeProcesses()
    {
        // Kill any stale Chrome processes from previous runs so we get a clean window.
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("chrome"))
        {
            try
            {
                process.Kill();
                process.WaitForExit(5000);
            }
            catch
            {
                // Best effort.
            }
        }
    }

    [TearDown]
    public void StopSpeechIfStillPlaying()
    {
        // A failure mid-passage otherwise leaves Read&Write talking until the next test kills it.
        // This is emergency cleanup only; the natural-completion test never calls Stop in its
        // normal flow.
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
            try
            {
                if (_browser is not null)
                {
                    try
                    {
                        _browser.BrowserWindow.Close();
                    }
                    catch (Exception ex)
                    {
                        TestContext.WriteLine($"[RW_E2E] Best-effort Chrome close during teardown failed: {ex.Message}");
                    }

                    Thread.Sleep(500);
                }
            }
            finally
            {
                _toolbar = null;
                _browser = null;
            }
        }
    }

    /// <summary>
    /// Verifies that speech playback in Chrome completes naturally (without clicking Stop) and that the Play button returns from red to black after the passage is read aloud. The test also confirms that the Play button remains red for at least 5 seconds during active playback.
    /// </summary>
    [Test]
    public async Task Chrome_PlaySpeech_CompletesNaturally_ReturnsPlayButtonFromRedToBlack()
    {
        var pageServer = new LocalhostTestPageServer(BuildSpeechTestPage());

        TestContext.WriteLine(
            $"Localhost test page server started at: {pageServer.BaseUrl}");

        try
        {
            var (toolbar, chromeWindow) =
                SetupChromeSpeechScenario(pageServer);

            Evidence.Step("Confirm Play is black before playback", () =>
            {
                Assert.That(
                    toolbar.WaitUntilPlayIsBlack(TimeSpan.FromSeconds(1)),
                    Is.True,
                    "Play button was not black before playback started.");
            });

            Evidence.Step(
                "Click Play on the Read&Write toolbar",
                () => toolbar.ClickPlay());

            Evidence.Step("Confirm Play turns red", () =>
            {
                Assert.That(
                    toolbar.WaitUntilPlayIsRed(PlaybackStateTimeout),
                    Is.True,
                    "Play button did not turn red after Play was clicked.");
            });

            var playbackTimer = System.Diagnostics.Stopwatch.StartNew();

            TestContext.WriteLine(
                "[RW_E2E] Playback RED confirmed; minimum-duration timer started.");

            // The frame the vision check is asked about, captured mid-speech so the overlay
            // is visible. Retaken each iteration of the loop so the last one is used.
            string? visionFramePath = null;

            Evidence.Step("Verify active playback lasts at least 5 seconds", () =>
            {
                TimeSpan? unknownSince = null;

                while (true)
                {
                    ReadWriteToolbar.PlayButtonVisualState state;

                    try
                    {
                        state = toolbar.GetPlayButtonVisualState(
                            TimeSpan.FromMilliseconds(250));
                    }
                    catch (InvalidOperationException ex)
                    {
                        TestContext.WriteLine(
                            $"[RW_E2E] Play button temporarily unavailable at "
                            + $"{playbackTimer.Elapsed.TotalSeconds:0.0}s: "
                            + ex.Message);

                        state = ReadWriteToolbar.PlayButtonVisualState.Unknown;
                    }

                    var elapsed = playbackTimer.Elapsed;

                    if (state == ReadWriteToolbar.PlayButtonVisualState.Red)
                    {
                        unknownSince = null;

                        TestContext.WriteLine(
                            $"[RW_E2E] Play RED at {elapsed.TotalSeconds:0.0}s.");

                        if (elapsed >= MinimumActivePlaybackDuration)
                        {
                            TestContext.WriteLine(
                                $"[RW_E2E] Minimum active playback confirmed: "
                                + $"RED observed at {elapsed.TotalSeconds:0.0}s.");

                            // Capture a mid-speech frame for the AI vision check. CaptureRegionOnly
                            // is used (not CheckAsync) because it does not focus the window, which
                            // would dismiss the overlay. The frame is taken here, while speech is
                            // still in flight, so the highlight is visible.
                            visionFramePath = AiEyes.CaptureRegionOnly(
                                chromeWindow.BoundingRectangle,
                                VisionCheckFrameFileName);

                            break;
                        }
                    }
                    else if (state == ReadWriteToolbar.PlayButtonVisualState.Black)
                    {
                        Assert.Fail(
                            $"Speech completed too early. "
                            + $"Play returned from red to black after "
                            + $"{elapsed.TotalSeconds:0.0}s; "
                            + $"RED must remain active for at least "
                            + $"{MinimumActivePlaybackDuration.TotalSeconds:0.0}s.");
                    }
                    else
                    {
                        unknownSince ??= elapsed;

                        var unknownDuration =
                            elapsed - unknownSince.Value;

                        Assert.That(
                            unknownDuration,
                            Is.LessThan(TimeSpan.FromSeconds(1)),
                            $"Play button could not be observed for "
                            + $"{unknownDuration.TotalSeconds:0.0}s while playback was active.");
                    }

                    Thread.Sleep(100);
                }
            });

            Evidence.Step("Wait for speech to finish naturally", () =>
            {
                Assert.That(
                    toolbar.WaitUntilPlayIsBlack(RwConfiguration.SpeechTimeout),
                    Is.True,
                    $"Play button did not return from red to black after "
                    + $"natural speech completion within "
                    + $"{RwConfiguration.SpeechTimeout.TotalSeconds:0}s.");
            });

            Evidence.Step("Confirm final Play state is black", () =>
            {
                Assert.That(
                    toolbar.WaitUntilPlayIsBlack(TimeSpan.FromSeconds(1)),
                    Is.True,
                    "Play button did not remain black after natural speech completion.");
            });

            TestContext.WriteLine(
                $"[RW_E2E] Playback lifecycle confirmed: "
                + $"BLACK -> RED -> RED >= "
                + $"{MinimumActivePlaybackDuration.TotalSeconds:0}s "
                + "-> natural BLACK.");

            // The AI vision check judges the pixels on the mid-speech frame captured above.
            // It runs last, after speech has completed, because the request takes seconds and
            // nothing else may wait on it.
            Assert.That(
                visionFramePath, Is.Not.Null,
                "No frame was captured while speech was active, so there is nothing to show the vision check.");

            var speechProfile = RwSpeechProfile.TryRead();
            var highlightColorName = speechProfile?.BackColor.ToLowerInvariant() ?? "yellow";

            await Evidence.StepAsync(
                "Ask AI Eyes whether the captured frame shows the speech highlight overlay",
                () => AiEyes.CheckCapturedAsync(
                    visionFramePath!,
                    "This is a Google Chrome page with Read&Write speech highlighting. "
                    + $"Answer Yes if one sentence has a {highlightColorName} background, "
                    + "except for exactly one word in that same sentence whose background is blue. "
                    + "The blue active-word highlight replaces the sentence background color for that word. "
                    + "Otherwise answer No. Begin with Yes or No.",
                    "Yes",
                    temperature: 0,
                    imageDetail: "high"));

            Evidence.AttachScreensWithElement(
                chromeWindow,
                "Chrome page after natural completion — Play is black");
        }
        finally
        {
            CleanupChromeSpeechScenario(pageServer);
        }
    }

    /// <summary>
    /// Shared setup for the Chrome speech scenarios: launches Chrome, navigates to the
    /// localhost speech test page, attaches the Read&amp;Write toolbar, and focuses the
    /// content area with all text selected so Read&amp;Write has a selection to read.
    /// </summary>
    private (ReadWriteToolbar toolbar, FlaUI.Core.AutomationElements.Window chromeWindow) SetupChromeSpeechScenario(LocalhostTestPageServer pageServer)
    {
        var chromeWindow = Evidence.Step("Launch Google Chrome and wait for the main window", () =>
        {
            var chromeApp = Apps.LaunchChrome();
            return chromeApp.GetMainWindow(Apps.Automation, RwConfiguration.DefaultUiTimeout)
                ?? throw new InvalidOperationException(
                    "Chrome main window not found within the timeout. " +
                    "Ensure Chrome is installed and the agent has an interactive desktop session.");
        });

        _browser = new ChromeBrowser(chromeWindow);
        TestContext.WriteLine($"Chrome window ready: '{chromeWindow.Title}'");

        // Give the RW Desktop Support extension time to establish its Native Messaging connection to RW.
        TestContext.WriteLine("Waiting for RW extension to connect to RW app...");
        System.Threading.Thread.Sleep(1000);

        Evidence.Step($"Navigate to the localhost speech test page ({pageServer.BaseUrl})", () =>
        {
            _browser!.NavigateAndWaitFor(pageServer.BaseUrl, PageHeading, TimeSpan.FromSeconds(5));
        });

        // Reload forces the extension to re-inject its content scripts into the page.
        Evidence.Step("Reload page to ensure RW extension content scripts are active", () =>
        {
            _browser!.ReloadAndWaitFor(PageHeading, TimeSpan.FromSeconds(30));
        });

        // Resolve the toolbar before the final Chrome focus/selection step. Looking up toolbar
        // controls may foreground Read&Write, while Play must read from Chrome.
        var toolbar = Evidence.Step("Attach to the Read&Write toolbar", GetReadAndWriteToolbar);
        _toolbar = toolbar;

        // Focus the Chrome window and select all content so Read&Write has a selection to read.
        Evidence.Step("Focus the Chrome window and select all content", () =>
        {
            _browser!.ClickContentArea();
            _browser.SelectAllContent();
        });

        return (toolbar, chromeWindow);
    }

    /// <summary>
    /// Shared cleanup for the Chrome speech scenarios: closes the Chrome window, kills any
    /// </summary>
    /// <param name="pageServer"></param>
    private void CleanupChromeSpeechScenario(
        LocalhostTestPageServer pageServer)
    {
        try
        {
            if (_browser is not null)
            {
                try
                {
                    _browser.BrowserWindow.Close();
                }
                catch (Exception ex)
                {
                    TestContext.WriteLine(
                        $"[RW_E2E] Chrome window close failed: {ex.Message}");
                }
            }

            try
            {
                RwProcessLookup.KillIfRunning("chrome");
            }
            catch (Exception ex)
            {
                TestContext.WriteLine(
                    $"[RW_E2E] Chrome process cleanup failed: {ex.Message}");
            }

            try
            {
                RwProcessLookup.KillIfRunning("ReadAndWrite");
            }
            catch (Exception ex)
            {
                TestContext.WriteLine(
                    $"[RW_E2E] Read&Write process cleanup failed: {ex.Message}");
            }
        }
        finally
        {
            pageServer.Dispose();
            _toolbar = null;
            _browser = null;
        }
    }

    /// <summary>
    /// Builds the speech test page: a heading and the passage that Read&amp;Write reads aloud
    /// with dual-color highlighting.
    /// </summary>
    private static string BuildSpeechTestPage()
    {
        return """
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8" />
                <title>Read&amp;Write Speech Test Page</title>
            </head>
            <body>
                <h1>Read&amp;Write Speech Test</h1>
                <p>
            """ + Passage + """
                </p>
            </body>
            </html>
            """;
    }
}