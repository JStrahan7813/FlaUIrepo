using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Tools;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Prefer <see cref="Retry"/> over Thread.Sleep for UI readiness.
/// </summary>
public static class UiRetry
{
    public static AutomationElement? FindFirstDescendant(
        AutomationElement root,
        Func<ConditionFactory, ConditionBase> condition,
        TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var automation = root.Automation;
        return Retry.WhileNull(
                () =>
                {
                    try
                    {
                        return root.FindFirstDescendant(condition(automation.ConditionFactory));
                    }
                    catch
                    {
                        return null;
                    }
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    public static AutomationElement? FindFirstChild(
        AutomationElement root,
        Func<ConditionFactory, ConditionBase> condition,
        TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var automation = root.Automation;
        return Retry.WhileNull(
                () =>
                {
                    try
                    {
                        return root.FindFirstChild(condition(automation.ConditionFactory));
                    }
                    catch
                    {
                        return null;
                    }
                },
                t,
                RwConfiguration.ShortUiPoll)
            .Result;
    }
}
