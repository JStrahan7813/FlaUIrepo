using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using NUnit.Framework;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Finds and dismisses the "Read&amp;Write has stopped working" dialog that can appear when the
/// Workplace Suite window is closed or killed while Read&amp;Write is still talking to it.
/// </summary>
public static class RwCrashDialog
{
    private const string CrashText = "has stopped working";
    private const string CloseButtonName = "Close the program";

    /// <summary>
    /// Waits <paramref name="delay"/> (default 3 seconds) for the dialog to appear, then clicks
    /// "Close the program" on every instance found. Returns <c>true</c> when a dialog was dismissed.
    /// Always attaches a screenshot as evidence when a dialog is found. Never throws.
    /// </summary>
    public static bool DismissIfPresent(AutomationBase automation, TimeSpan? delay = null)
    {
        try
        {
            Thread.Sleep(delay ?? TimeSpan.FromSeconds(3));

            var dismissed = false;
            foreach (var window in automation.GetDesktop().FindAllChildren(cf => cf.ByControlType(ControlType.Window)))
            {
                try
                {
                    if (window.FindFirstDescendant(cf => cf.ByName(CrashText, FlaUI.Core.Definitions.PropertyConditionFlags.MatchSubstring)) is null)
                        continue;

                    TestContext.Progress.WriteLine(
                        $"[RW_E2E] Read&Write crash dialog found ('{window.Name}'); closing it.");
                    Evidence.AttachScreen("Read&Write crash dialog before closing");

                    var close = window.FindFirstDescendant(cf => cf.ByName(CloseButtonName));
                    if (close is not null)
                    {
                        var invoke = close.Patterns.Invoke.PatternOrDefault;
                        if (invoke is not null) invoke.Invoke();
                        else close.Click();
                    }
                    else
                    {
                        window.AsWindow().Close();
                    }
                    dismissed = true;
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException
                                           or FlaUI.Core.Exceptions.ElementNotAvailableException)
                {
                    // Window disappeared while being inspected.
                }
            }
            return dismissed;
        }
        catch (Exception ex)
        {
            TestContext.WriteLine($"[RW_E2E] Crash dialog check failed: {ex.Message}");
            return false;
        }
    }
}
