using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>UIA synchronisation for the Workplace Suite apps (Summaries, Refine); AiEyes verifies the visible content.</summary>
public sealed class WorkplaceSuitePanel
{
    private const string SummariesCopyName = "Copy content to clipboard";
    private const string ApplyLensName = "Apply Lens";
    /// <summary>Caption of Refine's submit button (<c>translator.buttonRewrite</c> in the Suite bundle).</summary>
    private const string RefineRewriteName = "Rewrite Message";
    private const int DefaultPollIntervalMilliseconds = 500;
    private readonly Window _window;

    public WorkplaceSuitePanel(Window window) => _window = window;

    public static Window WaitForWindow(AutomationBase automation, string executablePath) =>
        Retry.WhileNull(() => FindWindow(automation, executablePath, SummariesCopyName),
            TimeSpan.FromSeconds(40), TimeSpan.FromMilliseconds(DefaultPollIntervalMilliseconds)).Result
        ?? throw new InvalidOperationException(
            "Workplace Suite did not expose the expected English UI within 40 seconds. Check its installation, "
            + "model download, language and UIA accessibility.");

    /// <summary>
    /// Waits for the Refine window to appear and returns it. It deliberately does nothing else: no
    /// focus change, no scrolling and no button lookup, so Read&amp;Write and Workplace Suite can load
    /// the Word selection undisturbed. The Rewrite Message button sits below the visible area and is
    /// only exposed after the caller scrolls the window down.
    /// </summary>
    public static Window WaitForRefineWindow(AutomationBase automation, string executablePath)
    {
        var window = Retry.WhileNull(() =>
        {
            try
            {
                var found = FindWindow(automation, executablePath);
                return found is not null && IsRefineWindow(found) ? found : null;
            }
            catch (System.Runtime.InteropServices.COMException) { return null; }
            catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return null; }
        }, TimeSpan.FromSeconds(20), RwConfiguration.ShortUiPoll).Result;

        if (window is null)
        {
            Evidence.AttachScreen("Screen when the Refine window did not appear");
            throw new InvalidOperationException("The Refine window did not appear within 20 seconds.");
        }
        return window;
    }

    private static bool IsRefineWindow(Window window)
    {
        try { return window.Title?.Contains("Refine", StringComparison.OrdinalIgnoreCase) == true; }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException
                                   or FlaUI.Core.Exceptions.ElementNotAvailableException) { return false; }
    }
    /// <summary>
    /// Finds the Suite window belonging to <paramref name="executablePath"/> in a single pass.
    /// When supplied, <paramref name="markerName"/> identifies the requested app by a control name.
    /// </summary>
    public static Window? FindWindow(AutomationBase automation, string executablePath, string? markerName = null)
    {
        foreach (var process in Process.GetProcessesByName("Workplace Suite"))
        {
            using (process)
            {
                try
                {
                    if (!string.Equals(process.MainModule?.FileName, executablePath,
                            StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var app = Application.Attach(process.Id);
                    foreach (var window in app.GetAllTopLevelWindows(automation))
                    {
                        var bounds = window.Properties.BoundingRectangle.ValueOrDefault;
                        if (bounds.Width > 0 && bounds.Height > 0
                            && (markerName is null || window.FindFirstDescendant(cf => cf.ByName(markerName)) is not null))
                            return window;
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
                                           or InvalidOperationException
                                           or System.Runtime.InteropServices.COMException
                                           or FlaUI.Core.Exceptions.ElementNotAvailableException)
                {
                    // The launcher and renderer processes can exit or replace their windows.
                }
            }
        }
        return null;
    }

    /// <summary>The Copy button becomes enabled when Summaries has generated output.</summary>
    public bool HasSummariesOutput()
    {
        try
        {
            return FindButton(SummariesCopyName)?.Properties.IsEnabled.ValueOrDefault == true;
        }
        catch (System.Runtime.InteropServices.COMException) { return false; }
        catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return false; }
    }

    // Button readiness only synchronises the capture; AiEyes judges the visible output.
    public void WaitForOutput()
    {
        var lastButtonStates = "<UIA read unavailable>";
        var ready = WaitUntil(() =>
        {
            var buttons = _window.FindAllDescendants(cf => cf.ByControlType(ControlType.Button));
            lastButtonStates = buttons.Length == 0 ? "<no buttons>" : string.Join("; ",
                buttons.Select(button => $"'{button.Name}': enabled={button.Properties.IsEnabled.ValueOrDefault}"));
            return buttons.Any(button => button.Name == ApplyLensName && button.Properties.IsEnabled.ValueOrDefault)
                && buttons.Any(button => button.Name == SummariesCopyName && button.Properties.IsEnabled.ValueOrDefault);
        }, TimeSpan.FromMinutes(3));

        if (!ready)
        {
            Evidence.AttachScreensWithElement(_window, "Summaries before output readiness exception");
            throw new InvalidOperationException(
                $"Summaries Copy and Apply Lens buttons did not become enabled within 3 minutes; last UIA button states: {lastButtonStates}");
        }
    }

    /// <summary>
    /// Waits until Refine's Rewrite Message button exists and is enabled. Call it after the window
    /// has been scrolled down, when the button is exposed to UIA.
    /// </summary>
    public void WaitForRewriteMessageEnabled(TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(20);
        var ready = WaitUntil(() => FindButton(RefineRewriteName)?.Properties.IsEnabled.ValueOrDefault == true, limit);
        if (!ready)
        {
            Evidence.AttachScreensWithElement(_window, "Refine when Rewrite Message did not become enabled");
            throw new InvalidOperationException(
                $"Refine's \"{RefineRewriteName}\" button did not become enabled within {limit.TotalSeconds:F0} seconds.");
        }
    }
    /// <summary>Clicks Refine's Rewrite Message button to generate the rewritten output.</summary>
    public void ClickRewriteMessage()
    {
        var button = FindButton(RefineRewriteName)
                     ?? throw new InvalidOperationException(
                         $"Refine's \"{RefineRewriteName}\" button was not found.");

        var invoke = button.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
        {
            invoke.Invoke();
            return;
        }

        button.AsButton().Click();
    }

    /// <summary>
    /// Maximises the Suite window. It opens narrow, so the Intent Translator input and the
    /// generated result sit below the visible area and a window-region screenshot misses them.
    /// </summary>
    public bool Maximize()
    {
        try
        {
            var pattern = _window.Patterns.Window.PatternOrDefault;
            if (pattern is null)
                return false;

            if (!pattern.CanMaximize)
                return pattern.WindowVisualState == WindowVisualState.Maximized;

            pattern.SetWindowVisualState(WindowVisualState.Maximized);
            return true;
        }
        catch (System.Runtime.InteropServices.COMException) { return false; }
        catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return false; }
    }

    /// <summary>
    /// Reads the message input through Chromium's ValuePattern, or <c>null</c> when no Edit
    /// control exposes a value. The deterministic counterpart to the AiEyes screenshot check.
    /// </summary>
    public string? TryGetInputText()
    {
        try
        {
            foreach (var edit in _window.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit)))
            {
                var value = edit.Patterns.Value.PatternOrDefault?.Value.Value;
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            return null;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return null; }
    }

    private AutomationElement? FindButton(string name) =>
        _window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)));

    private bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        return Retry.WhileFalse(
            () =>
            {
                try
                {
                    return condition();
                }
                catch (System.Runtime.InteropServices.COMException) { return false; }
                catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return false; }
            },
            timeout,
            TimeSpan.FromMilliseconds(DefaultPollIntervalMilliseconds)).Result;
    }
}
