using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Tools;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;
using System.Runtime.InteropServices;
using System.Linq;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// Read&amp;W toolbar and chrome. Replace placeholder <see cref="AutomationIds"/> with values from Accessibility Insights.
/// </summary>
public sealed class ReadWriteToolbar : RwPageBase
{
    public ReadWriteToolbar(Window mainWindow)
        : base(mainWindow)
    {
    }

    /// <summary>Example: Play / TTS control — set the real AutomationId from Accessibility Insights.</summary>
    public Button? TryGetPlayButton(TimeSpan? timeout = null)
    {
        var el = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByAutomationId(AutomationIds.PlayButton),
            timeout);
        return el?.AsButton();
    }

    public void ClickPlay(TimeSpan? timeout = null)
    {
        var btn = TryGetPlayButton(timeout)
                  ?? throw new InvalidOperationException(
                      $"Play button not found. Update {nameof(AutomationIds)}.{nameof(AutomationIds.PlayButton)}.");
        Focus();
        btn.Click();
    }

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

        Focus();
        // Prefer UIA InvokePattern over Mouse.Click — Invoke works on non-interactive CI
        // agents where SendInput (used by mouse simulation) is denied.
        var invoke = el.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
        {
            invoke.Invoke();
            return;
        }

        var button = el.AsButton();
        if (button is not null)
        {
            button.Click();
            return;
        }

        throw new InvalidOperationException($"Dictionary control was found but is not invokable (ControlType={el.ControlType}).");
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

    private static class AutomationIds
    {
        public const string PlayButton = "Play";
    }

    private static class Names
    {
        public const string DictionaryButton = "Dictionary";
        public const string SignInButton = "Sign in";
        public const string ShowReadAndWriteButton = "Show Read&Write";
        public const string MoreButton = "More";
        /// <summary>Verified with Accessibility Insights. AutomationId is PART_ActiveButton.</summary>
        public const string HighlightButton = "Highlight Yellow";
    }

    private AutomationElement? TryGetDictionaryElement(TimeSpan? timeout)
    {
        ExpandToolbarIfCollapsed(TimeSpan.FromSeconds(3));

        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var element = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.DictionaryButton)),
            t);

        if (element is not null)
            return element;

        var more = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Button).And(cf.ByName(Names.MoreButton)),
            TimeSpan.FromSeconds(2))?.AsButton();

        if (more is not null)
        {
            Focus();
            var moreInvoke = more.Patterns.Invoke.PatternOrDefault;
            if (moreInvoke is not null)
                moreInvoke.Invoke();
            else
                more.Click();
            element = UiRetry.FindFirstDescendant(
                Window,
                cf => cf.ByName(Names.DictionaryButton),
                TimeSpan.FromSeconds(5));
        }

        return element;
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
