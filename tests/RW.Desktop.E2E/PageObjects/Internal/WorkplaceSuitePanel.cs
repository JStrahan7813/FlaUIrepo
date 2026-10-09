using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>UIA synchronisation for Summaries; AiEyes verifies the visible content.</summary>
public sealed class WorkplaceSuitePanel
{
    private const string SummariesCopyName = "Copy content to clipboard";
    private const string ApplyLensName = "Apply Lens";
    private const int DefaultPollIntervalMilliseconds = 500;
    private readonly Window _window;

    public WorkplaceSuitePanel(Window window) => _window = window;

    public static Window WaitForWindow(AutomationBase automation, string executablePath)
    {
        return Retry.WhileNull(() =>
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
                            var marker = window.FindFirstDescendant(cf => cf.ByName(SummariesCopyName));
                            var bounds = window.Properties.BoundingRectangle.ValueOrDefault;
                            if (marker is not null && bounds.Width > 0 && bounds.Height > 0)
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
        }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(DefaultPollIntervalMilliseconds)).Result
        ?? throw new InvalidOperationException(
            "Workplace Suite did not expose the expected English UI within 30 seconds. Check its installation, "
            + "model download, language and UIA accessibility.");
    }

    // Button readiness only synchronises the capture; AiEyes judges the visible output.
    public void WaitForOutput()
    {
        var ready = Retry.WhileFalse(() =>
        {
            try
            {
                var buttons = _window.FindAllDescendants(cf => cf.ByControlType(ControlType.Button));
                return buttons.Any(button => button.Name == SummariesCopyName && button.Properties.IsEnabled.ValueOrDefault)
                    && buttons.Any(button => button.Name == ApplyLensName && button.Properties.IsEnabled.ValueOrDefault);
            }
            catch (System.Runtime.InteropServices.COMException) { return false; }
            catch (FlaUI.Core.Exceptions.ElementNotAvailableException) { return false; }
        }, TimeSpan.FromMinutes(3), TimeSpan.FromMilliseconds(DefaultPollIntervalMilliseconds)).Result;

        if (!ready)
            throw new InvalidOperationException("Summaries Copy and Apply Lens buttons did not become enabled; generation may have failed.");
    }
}
