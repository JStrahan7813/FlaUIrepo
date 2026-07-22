using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Microsoft Word document surface. Inspect with Accessibility Insights; structure varies by Word version.
/// </summary>
public sealed class WordDocument : RwPageBase
{
    public WordDocument(Window wordWindow)
        : base(wordWindow)
    {
    }

    public AutomationElement? TryFindDocumentPane(TimeSpan? timeout = null)
    {
        return UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Document),
            timeout);
    }

    public void FocusDocumentSurface()
    {
        Focus();
        var pane = TryFindDocumentPane() ?? throw new InvalidOperationException("Word document pane not found.");
        pane.Focus();
    }
}
