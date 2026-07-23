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

        // The search box is AutomationId='txtWord'. Wait for RW to populate it with the
        // looked-up word (it is empty until the Dictionary finishes its lookup).
        var editValue = Retry.WhileNull(
                () =>
                {
                    try
                    {
                        // Try the known search-box AutomationId first.
                        var byId = dictionaryWindow.FindFirstDescendant(
                            cf => cf.ByAutomationId("txtWord"));
                        if (byId is not null)
                        {
                            string? v = null;
                            if (byId.Patterns.Value.IsSupported)
                                v = byId.Patterns.Value.Pattern.Value.Value?.Trim();
                            else
                                v = byId.AsTextBox()?.Text?.Trim();
                            if (!string.IsNullOrEmpty(v))
                                return v;
                        }

                        // Fallback: any Edit whose value does not look like an internal ID.
                        var edits = dictionaryWindow.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit));
                        foreach (var edit in edits)
                        {
                            try
                            {
                                string? v = null;
                                if (edit.Patterns.Value.IsSupported)
                                    v = edit.Patterns.Value.Pattern.Value.Value?.Trim();
                                else
                                    v = edit.AsTextBox()?.Text?.Trim();
                                if (!string.IsNullOrEmpty(v) && !v.StartsWith("_"))
                                    return v;
                            }
                            catch { /* skip */ }
                        }
                        return null;
                    }
                    catch { return null; }
                },
                TimeSpan.FromSeconds(15),
                RwConfiguration.ShortUiPoll)
            .Result;

        if (!string.IsNullOrEmpty(editValue))
            return editValue;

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
