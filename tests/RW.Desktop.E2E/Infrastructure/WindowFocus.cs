using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using System.Runtime.InteropServices;

namespace RW.Desktop.E2E.Infrastructure;

public static class WindowFocus
{
    public static void BringToForeground(Window window)
    {
        var focused = Retry.WhileFalse(
                () => TryFocusAndForeground(window),
                RwConfiguration.DefaultUiTimeout,
                RwConfiguration.ShortUiPoll)
            .Result;

        if (!focused)
            throw new InvalidOperationException("Could not bring window to foreground.");
    }

    private static bool TryFocusAndForeground(Window window)
    {
        try
        {
            window.Focus();
            window.SetForeground();
            return true;
        }
        catch (COMException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
