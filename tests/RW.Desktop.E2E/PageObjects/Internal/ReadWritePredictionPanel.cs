using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// One word offered by the Read&amp;Write Prediction panel.
/// </summary>
/// <param name="Position">
/// 1-based position in the suggestion list, taken from the item's <c>ListItem_{n}</c> AutomationId.
/// This is also the number of the function key that inserts the word.
/// </param>
/// <param name="Word">The suggested word, read from the list item's accessible name.</param>
/// <param name="Element">The list item, for clicking.</param>
public sealed record PredictionSuggestion(int Position, string Word, AutomationElement Element)
{
    /// <summary>Function key that inserts this suggestion (<c>F1</c> for the first word).</summary>
    public string FunctionKey => $"F{Position}";

    public override string ToString() => $"{FunctionKey} = {Word}";
}

/// <summary>
/// The standalone Read&amp;Write Prediction window, opened by the <c>Prediction</c> toolbar button.
/// It is a top-level window of the Read&amp;Write process, created on first use and closed when the
/// toolbar button is toggled off.
/// </summary>
/// <remarks>
/// Two details of this window drive the implementation below:
/// <list type="bullet">
///   <item>
///     The suggestion list is padded with <em>blank</em> items up to the engine's maximum, so the
///     item count is constant whether or not anything was predicted. Only items with a non-empty
///     name are real suggestions — see <see cref="GetSuggestions"/>.
///   </item>
///   <item>
///     The window also contains a second, hidden list box holding placeholder words, used only to
///     size the window. Every lookup here is therefore scoped to the real list box by its
///     AutomationId rather than searching the window for list items.
///   </item>
/// </list>
/// </remarks>
public sealed class ReadWritePredictionPanel : RwPageBase
{
    /// <summary>AutomationId of the prediction window itself.</summary>
    public const string WindowAutomationId = "RWPredictionWindow";

    /// <summary>Window title, localised from the same resource as the toolbar button caption.</summary>
    public const string WindowName = "Prediction";

    public ReadWritePredictionPanel(Window predictionWindow)
        : base(predictionWindow)
    {
    }

    /// <summary>
    /// Waits for the prediction window to appear among the Read&amp;Write top-level windows.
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
            $"Prediction window did not appear within {t.TotalSeconds:0}s. Expected a top-level Read&Write window "
            + $"with AutomationId \"{WindowAutomationId}\" (title \"{WindowName}\"). "
            + "If the Prediction toolbar button was found but nothing opened, check that the staged settings "
            + "profile has AppBar/FeatureItem[@FeatureName='Prediction']/@FeatureStatus set to true.");
    }

    /// <summary>
    /// Returns the words currently offered, in list order. Blank padding items are excluded, so an
    /// empty result means "predicted nothing", not "list not found".
    /// </summary>
    public IReadOnlyList<PredictionSuggestion> GetSuggestions(TimeSpan? timeout = null)
    {
        var listBox = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByAutomationId(AutomationIds.SuggestionListBox),
            timeout ?? RwConfiguration.DefaultUiTimeout)
            ?.AsListBox()
            ?? throw new InvalidOperationException(
                $"Prediction suggestion list not found (AutomationId \"{AutomationIds.SuggestionListBox}\").");

        ListBoxItem[] items;
        try
        {
            items = listBox.Items;
        }
        catch
        {
            return [];
        }

        var suggestions = new List<PredictionSuggestion>(items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            string word;
            try
            {
                word = item.Name?.Trim() ?? string.Empty;
            }
            catch
            {
                // The list is rebuilt on every keystroke; an item can go stale mid-enumeration.
                continue;
            }

            if (string.IsNullOrEmpty(word) || word == "PredictionPresentation.PredictionWord")
            {
                continue;
            }

            suggestions.Add(new PredictionSuggestion(ReadPosition(item, i), word, item));
        }

        return suggestions;
    }

    /// <summary>
    /// Polls until at least one word is offered, then returns the list.
    /// Returns an empty list if nothing is predicted within the timeout.
    /// </summary>
    public IReadOnlyList<PredictionSuggestion> WaitForSuggestions(TimeSpan? timeout = null)
    {
        return Retry.WhileEmpty(
                () => GetSuggestions(RwConfiguration.ShortUiPoll),
                timeout ?? RwConfiguration.DefaultUiTimeout,
                RwConfiguration.ShortUiPoll)
            .Result ?? [];
    }

    /// <summary>
    /// Clicks a suggestion, which is how Read&amp;Write inserts it into the document.
    /// </summary>
    /// <remarks>
    /// This must be a real mouse click. The window inserts on the <c>PreviewMouseLeftButtonUp</c>
    /// event; invoking or selecting the item through UI Automation changes the selection without
    /// inserting anything. Read&amp;Write restores the previously targeted application as the
    /// foreground window itself before it inserts, so the caller does not need to re-focus first.
    /// Insertion is also conditional on the profile's <c>Prediction/InsertOnWordClick</c> setting,
    /// which is <c>true</c> in every shipped profile.
    /// </remarks>
    public void ClickSuggestion(PredictionSuggestion suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (!suggestion.Element.IsAvailable)
            throw new InvalidOperationException(
                $"Prediction suggestion '{suggestion.Word}' is no longer available — the list was rebuilt "
                + "before it could be clicked. Read the suggestions again immediately before clicking.");

        suggestion.Element.Click();
    }

    /// <summary>Diagnostic dump of the words currently offered.</summary>
    public string GetSuggestionSnapshot()
    {
        try
        {
            var suggestions = GetSuggestions(TimeSpan.FromSeconds(2));
            return suggestions.Count == 0
                ? "<no words predicted>"
                : string.Join(", ", suggestions.Select(s => s.ToString()));
        }
        catch (Exception ex)
        {
            return $"<unavailable: {ex.Message}>";
        }
    }

    private static class AutomationIds
    {
        /// <summary>The visible suggestion list. A second, hidden list box in the same window has no AutomationId.</summary>
        public const string SuggestionListBox = "PredictionWordsListBox";

        /// <summary>Prefix of each list item's AutomationId; the suffix is the 1-based position.</summary>
        public const string ListItemPrefix = "ListItem_";
    }

    /// <summary>
    /// Reads the 1-based list position from the item's <c>ListItem_{n}</c> AutomationId, falling back
    /// to the enumeration order when the AutomationId is missing or malformed.
    /// </summary>
    private static int ReadPosition(AutomationElement item, int enumerationIndex)
    {
        try
        {
            var automationId = item.AutomationId;
            if (!string.IsNullOrEmpty(automationId)
                && automationId.StartsWith(AutomationIds.ListItemPrefix, StringComparison.Ordinal)
                && int.TryParse(automationId[AutomationIds.ListItemPrefix.Length..], out var position))
            {
                return position;
            }
        }
        catch
        {
            // Fall through to the positional default.
        }

        return enumerationIndex + 1;
    }

    private static Window? TryFind(Application rwApp, UIA3Automation automation)
    {
        try
        {
            foreach (var w in rwApp.GetAllTopLevelWindows(automation))
            {
                try
                {
                    if (IsPredictionWindow(w))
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
            // UIA enumeration can fail transiently while Read&Write creates the window.
        }

        return null;
    }

    private static bool IsPredictionWindow(Window w)
    {
        try
        {
            if (string.Equals(w.AutomationId, WindowAutomationId, StringComparison.Ordinal))
                return true;
        }
        catch
        {
            // Fall through to the title/name check.
        }

        try
        {
            if (string.Equals(w.Title, WindowName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch
        {
            // Fall through to the name check.
        }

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
