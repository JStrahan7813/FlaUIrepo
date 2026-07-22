using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// Dictionary tool window opened from the Read&amp;Write toolbar (window name / title <c>Dictionary</c>).
/// </summary>
public static class ReadWriteDictionaryDialog
{
    public const string WindowName = "Dictionary";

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
            $"Dictionary window did not appear. Expected a top-level window named \"{WindowName}\".");
    }

    public static bool IsVisible(Application rwApp, UIA3Automation automation)
    {
        return TryFind(rwApp, automation) is not null;
    }

    /// <summary>
    /// Tries to read the word currently being looked up from the Dictionary dialog.
    /// The dialog typically shows the searched word in a Text or Edit element near the top.
    /// Returns <c>null</c> if the element cannot be found within <paramref name="timeout"/>.
    /// </summary>
    public static string? TryGetLookedUpWord(Window dictionaryWindow, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;

        // Try an Edit/text-input element first (search box at the top of the panel).
        var edit = UiRetry.FindFirstDescendant(
            dictionaryWindow,
            cf => cf.ByControlType(ControlType.Edit),
            TimeSpan.FromSeconds(5));
        if (edit is not null)
        {
            try
            {
                if (edit.Patterns.Value.IsSupported)
                    return edit.Patterns.Value.Pattern.Value.Value?.Trim();
                return edit.AsTextBox()?.Text?.Trim();
            }
            catch { }
        }

        // Fall back to the first non-empty Text element (definition heading).
        var text = Retry.WhileNull(
                () =>
                {
                    try
                    {
                        return dictionaryWindow
                            .FindAllDescendants(cf => cf.ByControlType(ControlType.Text))
                            .FirstOrDefault(e =>
                            {
                                try { return !string.IsNullOrWhiteSpace(e.Name); }
                                catch { return false; }
                            });
                    }
                    catch { return null; }
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        try { return text?.Name?.Trim(); }
        catch { return null; }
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
            throw new InvalidOperationException("Dictionary window did not close in time.");
    }

    private static Window? TryFind(Application rwApp, UIA3Automation automation)
    {
        try
        {
            foreach (var w in rwApp.GetAllTopLevelWindows(automation))
            {
                try
                {
                    if (NameMatchesDictionary(w))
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

    private static bool NameMatchesDictionary(Window w)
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
