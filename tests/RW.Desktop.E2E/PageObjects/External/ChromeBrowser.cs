using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Google Chrome main window. Prefer AutomationId / Name from Accessibility Insights for your build.
/// </summary>
public sealed class ChromeBrowser : RwPageBase
{
    public ChromeBrowser(Window chromeWindow)
        : base(chromeWindow)
    {
    }

    public AutomationElement? TryFindAddressBar(TimeSpan? timeout = null)
    {
        return UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Edit),
            timeout);
    }
}
