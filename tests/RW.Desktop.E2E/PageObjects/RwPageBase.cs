using FlaUI.Core.AutomationElements;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects;

public abstract class RwPageBase
{
    protected RwPageBase(Window window)
    {
        Window = window;
    }

    protected Window Window { get; }

    protected void Focus()
    {
        WindowFocus.BringToForeground(Window);
    }
}
