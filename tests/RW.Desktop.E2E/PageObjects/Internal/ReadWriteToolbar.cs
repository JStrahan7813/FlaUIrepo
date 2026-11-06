using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Tools;
using System.Drawing;
using System.Drawing.Imaging;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using System.Runtime.InteropServices;
using System.Linq;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// Read&amp;Write toolbar and chrome. Every selector here is verified against build 12.0.9726;
/// confirm any new one with Accessibility Insights and record it in <c>docs/selectors.md</c>.
/// </summary>
public sealed class ReadWriteToolbar : RwPageBase
{
    public ReadWriteToolbar(Window mainWindow)
        : base(mainWindow)
    {
    }

    private Button? TryGetPlayButton(TimeSpan? timeout = null) =>
        TryGetFeatureElement(AutomationIds.PlayButton, Names.PlayButton, timeout)?.AsButton();

    /// <summary>Stop transport control.</summary>
    public Button? TryGetStopButton(TimeSpan? timeout = null) =>
        TryGetFeatureElement(AutomationIds.StopButton, Names.StopButton, timeout)?.AsButton();

    /// <summary>
    /// Starts speech. Read&amp;Write reads the target application's selection, or from its caret
    /// when nothing is selected.
    /// </summary>
    public void ClickPlay(TimeSpan? timeout = null) =>
        ClickTransport(AutomationIds.PlayButton, Names.PlayButton, timeout);

    /// <summary>Attaches a screenshot cropped to the Play button.</summary>
    public void CapturePlayButton(string attachmentName, TimeSpan? timeout = null)
    {
        var play = TryGetPlayButton(timeout)
                   ?? throw new InvalidOperationException(
                       BuildTransportNotFoundMessage(AutomationIds.PlayButton, Names.PlayButton));

        Evidence.AttachElement(play, attachmentName);
    }

    /// <summary>
    /// Pauses speech. While paused Read&amp;Write disables Play, Forward and Rewind — see
    /// <see cref="IsPlayEnabled"/>.
    /// </summary>
    public void ClickPause(TimeSpan? timeout = null) =>
        ClickTransport(AutomationIds.PauseButton, Names.PauseButton, timeout);

    /// <summary>
    /// Stops speech, which also removes the tracking highlighting from the target document and
    /// re-enables Play.
    /// </summary>
    public void ClickStop(TimeSpan? timeout = null) =>
        ClickTransport(AutomationIds.StopButton, Names.StopButton, timeout);

    /// <summary>
    /// Whether Play is enabled — the only playback state Read&amp;Write exposes to UI Automation.
    /// There is no <c>TogglePattern</c> and Stop is never disabled, but Play <em>is</em> disabled
    /// while speech is paused, so pausing and checking this proves it really was speaking.
    /// </summary>
    public bool IsPlayEnabled(TimeSpan? timeout = null)
    {
        var play = TryGetPlayButton(timeout)
                   ?? throw new InvalidOperationException(
                       BuildTransportNotFoundMessage(AutomationIds.PlayButton, Names.PlayButton));

        try
        {
            return play.IsEnabled;
        }
        catch (Exception ex) when (ex is COMException or ElementNotAvailableException)
        {
            return false;
        }
    }

    /// <summary>
    /// Polls until the Play button's enabled state equals <paramref name="expected"/>.
    /// </summary>
    public bool WaitUntilPlayEnabled(bool expected, TimeSpan? timeout = null)
    {
        return Retry.WhileFalse(
            () =>
            {
                try
                {
                    return IsPlayEnabled(RwConfiguration.ShortUiPoll) == expected;
                }
                catch (InvalidOperationException)
                {
                    // Button momentarily absent while the toolbar re-lays itself out.
                    return false;
                }
            },
            timeout ?? RwConfiguration.DefaultUiTimeout,
            RwConfiguration.ShortUiPoll).Result;
    }

    /// <summary>
    /// The visual state of the Play button icon as drawn by Read&amp;Write.
    /// <c>Black</c> means idle/stopped, <c>Purple</c> means actively reading.
    /// </summary>
    public enum PlayButtonVisualState
    {
        Unknown,
        Black,
        Purple,
    }

    // Convert DPI-virtualized UIA bounds to framebuffer pixels before capturing the screen.
    // Make the capture thread per-monitor-DPI-aware so CopyFromScreen uses that same coordinate space.
    private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new(-4);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    /// <summary>
    /// Captures the Play button and classifies its visual state by pixel color.
    /// The active Play indicator in Read&amp;Write is purple; the idle icon is dark/grey on a light
    /// toolbar background. The classification therefore looks for the active accent first and
    /// treats a visible non-background icon without that accent as the idle/black state.
    /// </summary>
    public PlayButtonVisualState GetPlayButtonVisualState(TimeSpan? timeout = null) =>
        ReadPlayButtonVisualSample(timeout).State;

    private (PlayButtonVisualState State, int PurpleCandidates, int MaxPurplePixelsOnBottomRow, int IdleCandidates, int SampledPixels, Rectangle Region)
        ReadPlayButtonVisualSample(TimeSpan? timeout = null)
    {
        var play = TryGetPlayButton(timeout)
                   ?? throw new InvalidOperationException(
                       BuildTransportNotFoundMessage(AutomationIds.PlayButton, Names.PlayButton));

        var bounds = play.BoundingRectangle;
        var region = AiEyes.ToPhysicalPixels(
            Rectangle.FromLTRB(bounds.X, bounds.Y, bounds.Right, bounds.Bottom));

        if (region.Width <= 0 || region.Height <= 0)
            return (PlayButtonVisualState.Unknown, 0, 0, 0, 0, region);

        using var bitmap = CapturePhysicalScreenRegion(region);

        var purpleCandidates = 0;
        var maxPurplePixelsOnBottomRow = 0;
        var idleCandidates = 0;
        var sampledPixels = 0;
        var bottomBandHeight = Math.Max(3, bitmap.Height / 4);

        for (var y = 0; y < bitmap.Height; y++)
        {
            var purplePixelsInRow = 0;

            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                sampledPixels++;

                // Keep the purple hue check tolerant for anti-aliasing and theme variations.
                var isPurple = pixel.R >= 90
                               && pixel.B >= 100
                               && pixel.R >= pixel.G + 20
                               && pixel.B >= pixel.G + 30;

                if (isPurple)
                {
                    purpleCandidates++;
                    purplePixelsInRow++;
                    continue;
                }

                // Idle Play is rendered dark/grey rather than as one exact RGB value. Count pixels
                // clearly darker than the ~240 light toolbar background, but do not let purple pixels
                // contribute to the idle state.
                if (Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) <= 210)
                    idleCandidates++;
            }

            if (y >= bitmap.Height - bottomBandHeight)
                maxPurplePixelsOnBottomRow = Math.Max(maxPurplePixelsOnBottomRow, purplePixelsInRow);
        }

        const int MinimumIconPixels = 20;
        var hasPurpleUnderline = maxPurplePixelsOnBottomRow >= Math.Max(2, region.Width / 4);
        var state = purpleCandidates >= MinimumIconPixels || hasPurpleUnderline
            ? PlayButtonVisualState.Purple
            : idleCandidates >= MinimumIconPixels
                ? PlayButtonVisualState.Black
                : PlayButtonVisualState.Unknown;

        TestContext.Progress.WriteLine(
            $"[RW_E2E] Play button visual state: {state} "
            + $"(purpleCandidates={purpleCandidates}, maxPurplePixelsOnBottomRow={maxPurplePixelsOnBottomRow}, "
            + $"idleCandidates={idleCandidates}, sampledPixels={sampledPixels}, "
            + $"region={region.Width}x{region.Height}, bounds={bounds})");

        return (state, purpleCandidates, maxPurplePixelsOnBottomRow, idleCandidates, sampledPixels, region);
    }

    private static Bitmap CapturePhysicalScreenRegion(Rectangle region)
    {
        var previousContext = SetThreadDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2);
        try
        {
            var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        finally
        {
            if (previousContext != IntPtr.Zero)
                SetThreadDpiAwarenessContext(previousContext);
        }
    }

    /// <summary>
    /// Polls until the Play button's visual state equals <paramref name="expected"/>.
    /// </summary>
    public bool WaitUntilPlayVisualState(PlayButtonVisualState expected, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var lastState = PlayButtonVisualState.Unknown;
        var lastPurple = 0;
        var lastPurpleBottomRow = 0;
        var lastIdle = 0;
        var lastSampled = 0;
        var lastRegion = Rectangle.Empty;
        PlayButtonVisualState? lastLoggedState = null;

        var result = Retry.WhileFalse(
            () =>
            {
                try
                {
                    var sample = ReadPlayButtonVisualSample(RwConfiguration.ShortUiPoll);
                    lastState = sample.State;
                    lastPurple = sample.PurpleCandidates;
                    lastPurpleBottomRow = sample.MaxPurplePixelsOnBottomRow;
                    lastIdle = sample.IdleCandidates;
                    lastSampled = sample.SampledPixels;
                    lastRegion = sample.Region;

                    if (lastLoggedState != sample.State)
                    {
                        lastLoggedState = sample.State;
                        TestContext.Progress.WriteLine(
                            $"[RW_E2E] Play button state changed to: {sample.State} "
                            + $"(purpleCandidates={sample.PurpleCandidates}, "
                            + $"maxPurplePixelsOnBottomRow={sample.MaxPurplePixelsOnBottomRow}, "
                            + $"idleCandidates={sample.IdleCandidates}, "
                            + $"sampledPixels={sample.SampledPixels}, region={sample.Region.Width}x{sample.Region.Height})");
                    }

                    return sample.State == expected;
                }
                catch (InvalidOperationException)
                {
                    // Button momentarily absent while the toolbar re-lays itself out.
                    return false;
                }
            },
            t,
            RwConfiguration.ShortUiPoll).Result;

        if (!result)
        {
            TestContext.Progress.WriteLine(
                $"[RW_E2E] WaitUntilPlayVisualState({expected}) timed out after {t.TotalSeconds:0}s. "
                + $"Last observed: purpleCandidates={lastPurple}, "
                + $"maxPurplePixelsOnBottomRow={lastPurpleBottomRow}, idleCandidates={lastIdle}, "
                + $"sampledPixels={lastSampled}, region={lastRegion.Width}x{lastRegion.Height}, "
                + $"lastState={lastState}.");
        }

        return result;
    }

    /// <summary>
    /// Waits until the Play button's purple indicator shows active reading.
    /// </summary>
    public bool WaitUntilPlayIsPurple(TimeSpan? timeout = null) =>
        WaitUntilPlayVisualState(PlayButtonVisualState.Purple, timeout);

    /// <summary>
    /// Waits until the Play button icon has returned to its idle black/dark state.
    /// </summary>
    public bool WaitUntilPlayIsBlack(TimeSpan? timeout = null) =>
        WaitUntilPlayVisualState(PlayButtonVisualState.Black, timeout);

    /// <summary>Dictionary tool on the toolbar (accessible name <c>Dictionary</c>).</summary>
    public Button? TryGetDictionaryButton(TimeSpan? timeout = null)
    {
        return TryGetDictionaryElement(timeout)?.AsButton();
    }

    public void ClickDictionary(TimeSpan? timeout = null)
    {
        var signInVisible = IsSignInButtonVisible(TimeSpan.FromSeconds(3));
        var el = TryGetDictionaryElement(timeout)
                  ?? throw new InvalidOperationException(
                      $"Dictionary button not found (Button named \"{Names.DictionaryButton}\"). "
                      + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
                      + $"Sign in button visible: {signInVisible}. "
                      + "If Dictionary is missing, verify Read&Write is signed in and selectors match this build.");

        InvokeOrClick(el, "Dictionary");
    }

    /// <summary>
    /// Highlight tool on the toolbar (accessible name <c>Highlight</c>).
    /// Verify the exact button name against your installed build using Accessibility Insights.
    /// </summary>
    public Button? TryGetHighlightButton(TimeSpan? timeout = null)
    {
        ExpandToolbarIfCollapsed(TimeSpan.FromSeconds(3));
        var el = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.HighlightButton)),
            timeout ?? RwConfiguration.DefaultUiTimeout);
        return el?.AsButton();
    }

    /// <summary>
    /// Clicks the Highlight button on the Read&amp;Write toolbar.
    /// Expands the toolbar first if it is in its collapsed ("mini") state.
    /// </summary>
    public void ClickHighlight(TimeSpan? timeout = null)
    {
        ExpandToolbarIfCollapsed(TimeSpan.FromSeconds(3));

        var el = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.HighlightButton)),
            timeout ?? RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException(
                $"Highlight button not found (Button named \"{Names.HighlightButton}\"). "
                + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
                + "Verify the button name with Accessibility Insights on the installed build.");

        var invoke = el.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
        {
            // Invoke via UIA pattern — does not require toolbar focus and preserves selection in Chrome/Word.
            invoke.Invoke();
            return;
        }

        var button = el.AsButton();
        if (button is not null)
        {
            button.Click();
            return;
        }

        throw new InvalidOperationException($"Highlight control was found but is not invokable (ControlType={el.ControlType}).");
    }

    /// <summary>
    /// Toggles the Prediction tool. The first click opens the standalone Prediction window
    /// (<see cref="ReadWritePredictionPanel"/>) and arms Read&amp;Write's function-key hook;
    /// the next click closes it again.
    /// </summary>
    /// <remarks>
    /// The Prediction window activates itself when it opens, so it takes the foreground away from
    /// the application being typed into. Re-focus that application before typing.
    /// </remarks>
    public void ClickPrediction(TimeSpan? timeout = null)
    {
        var signInVisible = IsSignInButtonVisible(TimeSpan.FromSeconds(3));
        var el = TryGetPredictionElement(timeout)
                 ?? throw new InvalidOperationException(
                     $"Prediction button not found (Button named \"{Names.PredictionButton}\", "
                     + $"AutomationId \"{AutomationIds.PredictionButton}\"). "
                     + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
                     + $"Sign in button visible: {signInVisible}. "
                     + "If Prediction is missing, check AppBar/FeatureItem[@FeatureName='Prediction']/@FeatureStatus "
                     + "in the staged settings profile — the exam profile turns it off.");

        // No Focus() call: the target application keeps the foreground until the Prediction
        // window itself takes it.
        InvokeOrClick(el, "Prediction");
    }

    public AutomationElement ClickSummaries(TimeSpan? timeout = null, Action? beforeInvoke = null)
    {
        var element = TryGetFeatureElement("SummariesButton", "Summaries", timeout)
                      ?? throw new InvalidOperationException(
                          "Summaries button not found. Use a Workplace profile with Workplace Suite installed. "
                          + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}.");

        // Toolbar expansion/overflow can take focus; restore the source after finding the button.
        beforeInvoke?.Invoke();
        if (!Retry.WhileFalse(() => element.IsEnabled,
                timeout ?? TimeSpan.FromSeconds(5), RwConfiguration.ShortUiPoll).Result)
            throw new InvalidOperationException("Summaries is disabled on the Read&Write toolbar after restoring the source focus.");

        InvokeOrClick(element, "Summaries");
        return element;
    }

    /// <summary>
    /// Clicks Refine, the Workplace Suite feature beside Summaries. AutomationId <c>RefineButton</c>
    /// is built from the icon name <c>Refine</c> (see <c>FeatureIconName="Refine"</c> in the staged
    /// settings profile and <c>RWAppBarViewModel.AddNewButton("Refine", ...)</c> in the app).
    /// Like Summaries, Read&amp;Write disables the button while the standalone app works
    /// (<c>AppBarListener.ClickButton</c>, case <c>Refine</c>).
    /// </summary>
    public AutomationElement ClickRefine(TimeSpan? timeout = null, Action? beforeInvoke = null)
    {
        var element = TryGetFeatureElement("RefineButton", "Refine", timeout)
                      ?? throw new InvalidOperationException(
                          "Refine button not found. Use a Workplace profile with Workplace Suite installed. "
                          + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}.");

        // Toolbar expansion/overflow can take focus; restore the source after finding the button.
        beforeInvoke?.Invoke();
        if (!Retry.WhileFalse(() => element.IsEnabled,
                timeout ?? TimeSpan.FromSeconds(5), RwConfiguration.ShortUiPoll).Result)
            throw new InvalidOperationException("Refine is disabled on the Read&Write toolbar after restoring the source focus.");

        InvokeOrClick(element, "Refine");
        return element;
    }

    /// <summary>
    /// Starts Screenshot Reader, which freezes the screen behind a full-screen selection overlay
    /// (<see cref="ReadWriteScreenshotReader"/>) for the user to drag a capture rectangle on.
    /// </summary>
    /// <remarks>
    /// Returns as soon as the overlay is on its way up: the overlay is modal on Read&amp;Write's own
    /// UI thread, but the UIA invoke is queued to that thread rather than executed on the caller's.
    /// No <c>Focus()</c> call — Screenshot Reader photographs the screen as it already is, so the
    /// target application does not need the foreground and stealing it would only repaint windows
    /// into the image the marquee is drawn over.
    /// </remarks>
    public void ClickScreenshotReader(TimeSpan? timeout = null)
    {
        var el = TryGetFeatureElement(AutomationIds.ScreenshotReaderButton, Names.ScreenshotReaderButton, timeout)
                 ?? throw new InvalidOperationException(
                     $"Screenshot Reader button not found (Button named \"{Names.ScreenshotReaderButton}\", "
                     + $"AutomationId \"{AutomationIds.ScreenshotReaderButton}\"). "
                     + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
                     + "Check AppBar/FeatureItem[@FeatureName='Screenshot Reader']/@FeatureStatus in the "
                     + "staged settings profile.");

        InvokeOrClick(el, Names.ScreenshotReaderButton);
    }

    /// <summary>Check It tool on the toolbar (accessible name <c>Check It</c>).</summary>
    public Button? TryGetCheckItButton(TimeSpan? timeout = null) =>
        TryGetFeatureElement(AutomationIds.CheckItButton, Names.CheckItButton, timeout)?.AsButton();

    /// <summary>
    /// Clicks Check It, which spell- and grammar-checks the current selection (or the whole
    /// document if nothing is selected) and opens the Check It window with any issues it finds.
    /// </summary>
    /// <remarks>
    /// No <c>Focus()</c> call, like <see cref="ClickHighlight"/>: focusing the toolbar would steal
    /// the foreground from the target application and can drop the selection Check It is meant to
    /// read. Invoking via the UIA pattern works without the toolbar taking focus.
    /// </remarks>
    public void ClickCheckIt(TimeSpan? timeout = null)
    {
        var el = TryGetFeatureElement(AutomationIds.CheckItButton, Names.CheckItButton, timeout)
                 ?? throw new InvalidOperationException(
                     $"Check It button not found (Button named \"{Names.CheckItButton}\", "
                     + $"AutomationId \"{AutomationIds.CheckItButton}\"). "
                     + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
                     + "Check AppBar/FeatureItem[@FeatureName='Check It']/@FeatureStatus in the "
                     + "staged settings profile.");

        InvokeOrClick(el, Names.CheckItButton);
    }

    /// <summary>
    /// Wait until the window is available and has a non-trivial size (layout / toolbar chrome starting).
    /// </summary>
    public bool WaitUntilVisible(TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.ToolbarUiTimeout;
        int consecutiveExceptions = 0;
        const int MaxConsecutiveExceptions = 10;

        return Retry.WhileFalse(
                () =>
                {
                    try
                    {
                        var isAvailable = Window.IsAvailable;
                        var bounds = Window.BoundingRectangle;
                        var isVisible = isAvailable && bounds.Width > 8 && bounds.Height > 8;
                        TestContext.Progress.WriteLine(
                            $"[RW_E2E] WaitUntilVisible check: IsAvailable={isAvailable} Bounds={bounds} Visible={isVisible}");
                        consecutiveExceptions = 0;
                        return isVisible;
                    }
                    catch (COMException ex)
                    {
                        consecutiveExceptions++;
                        // Log the first few, then suppress to avoid flooding output.
                        if (consecutiveExceptions <= 3)
                            TestContext.Progress.WriteLine($"[RW_E2E] WaitUntilVisible transient COMException (0x{ex.HResult:X8}): {ex.Message}");
                        else if (consecutiveExceptions == 4)
                            TestContext.Progress.WriteLine("[RW_E2E] WaitUntilVisible: further COMException logging suppressed.");
                        // After the threshold, bail early — the window is dead and won't recover.
                        if (consecutiveExceptions >= MaxConsecutiveExceptions)
                        {
                            TestContext.Progress.WriteLine(
                                $"[RW_E2E] WaitUntilVisible: {consecutiveExceptions} consecutive COMExceptions — window appears destroyed, returning false.");
                            return true; // break out; caller sees false via the outer bool inversion
                        }
                        return false;
                    }
                    catch (ElementNotAvailableException ex)
                    {
                        TestContext.Progress.WriteLine($"[RW_E2E] WaitUntilVisible transient ElementNotAvailableException: {ex.Message}");
                        return false;
                    }
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result
            && consecutiveExceptions < MaxConsecutiveExceptions;
    }

    /// <summary>
    /// Read&amp;Write builds every feature button's AutomationId as the feature name without spaces
    /// plus <c>"Button"</c>, so these are stable across locales — unlike the captions in
    /// <see cref="Names"/>.
    /// </summary>
    private static class AutomationIds
    {
        public const string PlayButton = "PlayButton";
        public const string PauseButton = "PauseButton";
        public const string StopButton = "StopButton";
        public const string PredictionButton = "PredictionButton";
        /// <summary>Read&amp;Write builds this one from the icon name <c>ScreenshotReader_</c>, trailing underscore included.</summary>
        public const string ScreenshotReaderButton = "ScreenshotReader_Button";
        /// <summary>Built from the icon name <c>CheckIt</c> (see <c>FeatureIconName="CheckIt"</c> in the staged settings profile).</summary>
        public const string CheckItButton = "CheckItButton";
    }

    private static class Names
    {
        public const string DictionaryButton = "Dictionary";
        public const string SignInButton = "Sign in";
        public const string ShowReadAndWriteButton = "Show Read&Write";
        public const string MoreButton = "More";
        /// <summary>Verified with Accessibility Insights. AutomationId is PART_ActiveButton.</summary>
        public const string HighlightButton = "Highlight Yellow";
        /// <summary>Caption comes from the same localised resource as the Prediction window title.</summary>
        public const string PredictionButton = "Prediction";
        public const string ScreenshotReaderButton = "Screenshot Reader";
        /// <summary>Caption for the <c>FeatureName="Check It"</c> toolbar button.</summary>
        public const string CheckItButton = "Check It";
        public const string PlayButton = "Play";
        public const string PauseButton = "Pause";
        public const string StopButton = "Stop";
    }

    /// <summary>
    /// Finds a feature button, preferring the locale-independent AutomationId over the caption and
    /// falling back to the <c>More</c> overflow. Shared by Prediction and the transport controls.
    /// </summary>
    private AutomationElement? TryGetFeatureElement(string automationId, string name, TimeSpan? timeout)
    {
        ExpandToolbarIfCollapsed(TimeSpan.FromSeconds(3));

        var element = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByAutomationId(automationId),
            timeout ?? RwConfiguration.DefaultUiTimeout);

        element ??= UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)),
            TimeSpan.FromSeconds(2));

        return element ?? TryFindInOverflowMenu(cf => cf.ByAutomationId(automationId));
    }

    /// <summary>
    /// Activates a transport control. Deliberately no <c>Focus()</c> call: Read&amp;Write reads
    /// whatever is the Win32 foreground window, so focusing the toolbar makes it read itself.
    /// </summary>
    private void ClickTransport(string automationId, string name, TimeSpan? timeout)
    {
        var element = TryGetFeatureElement(automationId, name, timeout)
                      ?? throw new InvalidOperationException(
                          BuildTransportNotFoundMessage(automationId, name));

        InvokeOrClick(element, name);
    }

    private string BuildTransportNotFoundMessage(string automationId, string name) =>
        $"{name} button not found (Button named \"{name}\", AutomationId \"{automationId}\"). "
        + $"Visible toolbar buttons: {GetButtonNamesSnapshot()}. "
        + $"Check AppBar/FeatureItem[@FeatureName='{name}']/@FeatureStatus in the staged settings "
        + "profile — the exam profile turns Stop off while leaving Play, Pause, Rewind and Forward on.";

    private AutomationElement? TryGetDictionaryElement(TimeSpan? timeout)
    {
        ExpandToolbarIfCollapsed(TimeSpan.FromSeconds(3));

        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var element = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.DictionaryButton)),
            t);

        // The overflow retry deliberately drops the ControlType filter.
        return element ?? TryFindInOverflowMenu(cf => cf.ByName(Names.DictionaryButton));
    }

    /// <summary>
    /// Finds the Prediction button, preferring the locale-independent AutomationId over the
    /// caption, and opening the <c>More</c> overflow if the toolbar is too narrow to show it.
    /// </summary>
    private AutomationElement? TryGetPredictionElement(TimeSpan? timeout) =>
        TryGetFeatureElement(AutomationIds.PredictionButton, Names.PredictionButton, timeout);

    /// <summary>
    /// Opens the <c>More</c> overflow menu, if the toolbar has one, and looks for the control again.
    /// Returns <c>null</c> when there is no overflow button or the control is not in it.
    /// </summary>
    private AutomationElement? TryFindInOverflowMenu(Func<ConditionFactory, ConditionBase> condition)
    {
        var more = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.MoreButton)),
            TimeSpan.FromSeconds(2))?.AsButton();

        if (more is null)
            return null;

        Focus();
        InvokeOrClick(more, Names.MoreButton);

        return UiRetry.FindFirstDescendant(Window, condition, TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Activates a toolbar control, preferring the UIA InvokePattern over a simulated mouse click.
    /// Invoke works on non-interactive CI agents where SendInput (used by mouse simulation) is denied.
    /// </summary>
    private static void InvokeOrClick(AutomationElement element, string controlDescription)
    {
        var invoke = element.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
        {
            invoke.Invoke();
            return;
        }

        var button = element.AsButton();
        if (button is not null)
        {
            button.Click();
            return;
        }

        throw new InvalidOperationException(
            $"{controlDescription} control was found but is not invokable (ControlType={element.ControlType}).");
    }

    private void ExpandToolbarIfCollapsed(TimeSpan? timeout)
    {
        var show = UiRetry.FindFirstDescendant(
                Window,
                cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.ShowReadAndWriteButton)),
                timeout)
            ?.AsButton();

        if (show is null)
            return;

        Focus();
        var invoke = show.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
            invoke.Invoke();
        else
            show.Click();
    }

    private string GetButtonNamesSnapshot()
    {
        try
        {
            var names = Window
                .FindAllDescendants(cf => cf.ByControlType(ControlType.Button))
                .Select(e => e.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToArray();

            return names.Length == 0 ? "<none>" : string.Join(", ", names);
        }
        catch
        {
            return "<unavailable>";
        }
    }

    public bool IsSignInButtonVisible(TimeSpan? timeout)
    {
        var el = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.SignInButton)),
            timeout);
        return el is not null;
    }
}
