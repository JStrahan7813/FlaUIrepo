using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// Check It window opened from the Read&amp;Write toolbar (window name / title <c>Check It</c>).
/// Spell/grammar-checks the current selection and lists any issues found, each with one or more
/// replacement suggestions.
/// </summary>
/// <remarks>
/// Unlike <see cref="ReadWriteDictionaryDialog"/> and <see cref="ReadWritePredictionPanel"/>, no
/// test has exercised this window before, so the selectors below are best-effort: they look for a
/// list of suggestion items first (the "green box" of replacement words) and fall back to any
/// button that is not one of the dialog's standard chrome controls (Close, Ignore, and so on).
/// Confirm the real AutomationIds with Accessibility Insights and tighten these selectors once the
/// window has been inspected on the installed build.
/// </remarks>
public static class ReadWriteCheckItDialog
{
    public const string WindowName = "Check It";

    /// <summary>Verified with Accessibility Insights: the button that applies a suggested fix.</summary>
    private static class AutomationIds
    {
        public const string FixIssueButton = "FixIssueButton";

        /// <summary>The listbox of alternate suggestion words for the current issue.</summary>
        public const string CheckItSuggestionListBox = "CheckItSuggestionListBox";
    }

    /// <summary>Public alias of <see cref="AutomationIds.FixIssueButton"/>, for tests to assert the correct control was clicked.</summary>
    public const string FixIssueButtonAutomationId = AutomationIds.FixIssueButton;

    /// <summary>Standard dialog chrome that must never be mistaken for a suggestion button.</summary>
    private static readonly string[] ChromeControlNames =
    [
        "Close", "Cancel", "OK", "Ignore", "Ignore All", "Ignore Once",
        "Add", "Add to dictionary", "Options", "Settings", "Help", "More",
        "Minimize", "Maximize", "System Menu Bar",
        "Move to next error", "Move to previous error", "Next", "Previous",
    ];

    /// <summary>
    /// Waits for a Read&amp;Write top-level window named <see cref="WindowName"/>.
    /// </summary>
    public static Window WaitUntilVisible(Application rwApp, UIA3Automation automation, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var result = Retry.WhileNull(
                () => TryFind(rwApp, automation),
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        return result ?? throw new InvalidOperationException(
            $"Check It window did not appear. Expected a top-level window named \"{WindowName}\".");
    }

    public static bool IsVisible(Application rwApp, UIA3Automation automation)
    {
        return TryFind(rwApp, automation) is not null;
    }

    public static void WaitUntilClosed(Application rwApp, UIA3Automation automation, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var closed = Retry.WhileFalse(
                () => TryFind(rwApp, automation) is null,
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        if (!closed)
            throw new InvalidOperationException("Check It window did not close in time.");
    }

    /// <summary>
    /// Candidate suggestion controls: verified with Accessibility Insights to be buttons with
    /// AutomationId <c>FixIssueButton</c> (the "green box" of replacement words Check It offers
    /// for a flagged issue). Falls back to any list item, then to any button whose caption is not
    /// standard dialog chrome, in case a future build changes the AutomationId.
    /// </summary>
    public static IReadOnlyList<AutomationElement> GetSuggestionElements(Window checkItWindow, TimeSpan? timeout = null)
    {
        try
        {
            var fixIssueButtons = checkItWindow
                .FindAllDescendants(cf => cf.ByAutomationId(AutomationIds.FixIssueButton))
                .ToArray();

            if (fixIssueButtons.Length > 0)
                return fixIssueButtons;
        }
        catch
        {
            // Fall through to the list item / button fallbacks.
        }

        try
        {
            var listItems = checkItWindow
                .FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
                .Where(HasNonEmptyName)
                .ToArray();

            if (listItems.Length > 0)
                return listItems;
        }
        catch
        {
            // Fall through to the button fallback.
        }

        try
        {
            return checkItWindow
                .FindAllDescendants(cf => cf.ByControlType(ControlType.Button))
                .Where(HasNonEmptyName)
                .Where(e => !ChromeControlNames.Contains(e.Name, StringComparer.OrdinalIgnoreCase))
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Polls until at least one suggestion appears, then returns them. Proves Check It flagged an
    /// issue in the selected text — an empty result after the timeout means nothing was flagged.
    /// </summary>
    /// <remarks>
    /// Waits for the verified <c>FixIssueButton</c> AutomationId specifically, for the full
    /// timeout, before ever trying the list-item/generic-button fallbacks. The fallbacks match
    /// dialog chrome (e.g. "Move to next error") that exists from the moment the window opens, so
    /// checking all three tiers on every poll — as <see cref="GetSuggestionElements"/> does — would
    /// let a fallback win the race and return before FixIssueButton has even rendered.
    /// </remarks>
    public static IReadOnlyList<AutomationElement> WaitForSuggestions(Window checkItWindow, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;

        var fixIssueButtons = Retry.WhileEmpty(
                () =>
                {
                    try
                    {
                        return checkItWindow
                            .FindAllDescendants(cf => cf.ByAutomationId(AutomationIds.FixIssueButton))
                            .ToArray();
                    }
                    catch
                    {
                        return [];
                    }
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        if (fixIssueButtons is { Length: > 0 })
            return fixIssueButtons;

        // FixIssueButton never appeared for the full timeout — fall back to the best-effort
        // selectors in case this build genuinely doesn't expose that AutomationId.
        return GetSuggestionElements(checkItWindow, RwConfiguration.ShortUiPoll);
    }

    /// <summary>
    /// Finds the alternate-word items inside the <c>CheckItSuggestionListBox</c> listbox for the
    /// currently-shown issue (e.g. "oil", "of", "oh", "or", "old" for "ol"). Items have no
    /// AutomationId of their own, so they're matched by exact <see cref="AutomationElement.Name"/>.
    /// </summary>
    public static IReadOnlyList<AutomationElement> GetSuggestionListItems(Window checkItWindow)
    {
        try
        {
            var list = checkItWindow
                .FindAllDescendants(cf => cf.ByAutomationId(AutomationIds.CheckItSuggestionListBox))
                .FirstOrDefault();

            if (list is null)
                return [];

            var items = list
                .FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
                .Where(HasNonEmptyName)
                .ToArray();

            return items.Length > 0 ? items : list.FindAllChildren().Where(HasNonEmptyName).ToArray();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Polls <c>CheckItSuggestionListBox</c> until a <see cref="ControlType.ListItem"/> whose
    /// caption exactly matches <paramref name="word"/> appears, and returns it (without clicking
    /// it). Exact match, not "contains": suggestion words are short ("of", "or", "oh") and could
    /// otherwise cross-match each other.
    /// </summary>
    public static AutomationElement WaitForSuggestionListItem(Window checkItWindow, string word, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;

        var match = Retry.WhileNull(
                () => GetSuggestionListItems(checkItWindow)
                    .FirstOrDefault(i => string.Equals(i.Name, word, StringComparison.OrdinalIgnoreCase)),
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        return match ?? throw new InvalidOperationException(
            $"No item matching '{word}' was found in the CheckItSuggestionListBox listbox. "
            + $"Items found: {string.Join(", ", GetSuggestionListItems(checkItWindow).Select(i => $"'{i.Name}'"))}. "
            + $"Dialog contents: {GetDiagnosticSnapshot(checkItWindow)}");
    }

    /// <summary>
    /// Finds the top <c>FixIssueButton</c> — the control that shows the currently-selected
    /// suggestion and, when clicked, applies it to the document.
    /// </summary>
    public static AutomationElement? FindFixIssueButton(Window checkItWindow)
    {
        try
        {
            return checkItWindow
                .FindAllDescendants(cf => cf.ByAutomationId(AutomationIds.FixIssueButton))
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Polls the top <c>FixIssueButton</c> until its caption exactly matches <paramref name="word"/>
    /// — proves that selecting an item in <c>CheckItSuggestionListBox</c> actually updated the
    /// control that will apply the fix, before that control is clicked.
    /// </summary>
    public static AutomationElement WaitForFixIssueButtonToShow(Window checkItWindow, string word, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;

        var match = Retry.WhileNull(
                () =>
                {
                    var button = FindFixIssueButton(checkItWindow);
                    return button is not null && string.Equals(button.Name, word, StringComparison.OrdinalIgnoreCase)
                        ? button
                        : null;
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        return match ?? throw new InvalidOperationException(
            $"The FixIssueButton never showed '{word}' after selecting it from the suggestions list. "
            + $"Current FixIssueButton caption: '{FindFixIssueButton(checkItWindow)?.Name}'. "
            + $"Dialog contents: {GetDiagnosticSnapshot(checkItWindow)}");
    }

    /// <summary>
    /// Clicks the first offered suggestion — the replacement word Check It suggests for the issue
    /// it flagged.
    /// </summary>
    public static void ClickFirstSuggestion(Window checkItWindow, TimeSpan? timeout = null)
    {
        var suggestions = WaitForSuggestions(checkItWindow, timeout);
        if (suggestions.Count == 0)
            throw new InvalidOperationException(
                "Check It offered no suggestions to click. Verify the selected text actually "
                + "contained a flagged issue and that the suggestion selectors in "
                + $"{nameof(ReadWriteCheckItDialog)} match the installed build.");

        suggestions[0].Click();
    }

    /// <summary>
    /// Closes the Check It window: tries a "Close" button first, then falls back to the window's
    /// own close chrome, then to Alt+F4.
    /// </summary>
    public static void Close(Window checkItWindow)
    {
        var closeButton = checkItWindow
            .FindAllDescendants(cf => cf.ByControlType(ControlType.Button))
            .FirstOrDefault(e => HasNonEmptyName(e) && string.Equals(e.Name, "Close", StringComparison.OrdinalIgnoreCase));

        if (closeButton is not null)
        {
            var invoke = closeButton.Patterns.Invoke.PatternOrDefault;
            if (invoke is not null)
                invoke.Invoke();
            else
                closeButton.AsButton()?.Click();
            return;
        }

        try
        {
            checkItWindow.Close();
            return;
        }
        catch
        {
            // Fall through to Alt+F4.
        }

        checkItWindow.Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
    }

    private static bool HasNonEmptyName(AutomationElement e)
    {
        try { return !string.IsNullOrWhiteSpace(e.Name); }
        catch { return false; }
    }

    /// <summary>
    /// Dumps every descendant's control type, name and AutomationId. The suggestion selectors above
    /// are a best-effort guess; when they find nothing, this reveals what the window actually
    /// contains so the real selectors can be filled in.
    /// </summary>
    public static string GetDiagnosticSnapshot(Window checkItWindow)
    {
        try
        {
            var lines = checkItWindow.FindAllDescendants().Select(e =>
            {
                string name = "?", automationId = "?", controlType = "?";
                try { name = e.Name ?? ""; } catch { /* stale element */ }
                try { automationId = e.AutomationId ?? ""; } catch { /* stale element */ }
                try { controlType = e.ControlType.ToString(); } catch { /* stale element */ }
                return $"[{controlType}] Name='{name}' AutomationId='{automationId}'";
            });
            return string.Join(" | ", lines);
        }
        catch (Exception ex)
        {
            return $"<unavailable: {ex.Message}>";
        }
    }

    private static Window? TryFind(Application rwApp, UIA3Automation automation)
    {
        try
        {
            foreach (var w in rwApp.GetAllTopLevelWindows(automation))
            {
                try
                {
                    if (NameMatchesCheckIt(w))
                        return w;
                }
                catch
                {
                    // Stale handle for a frame.
                }
            }
        }
        catch
        {
        }

        return null;
    }

    private static bool NameMatchesCheckIt(Window w)
    {
        if (string.Equals(w.Title, WindowName, StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            return string.Equals(w.Name, WindowName, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
