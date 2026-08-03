using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using NUnit.Framework;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Read&amp;Write often exposes a main HWND before UIA can attach (<see cref="UIA3Automation.FromHandle"/> throws
/// <see cref="Win32Exception"/>). The toolbar may also be a different top-level window than <see cref="Process.MainWindowHandle"/>.
/// </summary>
public static class RwWindowResolver
{
    /// <summary>
    /// Obtains an automation <see cref="Window"/> for the process, retrying until <paramref name="timeout"/> elapses.
    /// </summary>
    public static Window GetInteractiveWindow(Application app, UIA3Automation automation, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var deadline = DateTime.UtcNow + t;

        Window? bestEffortFallback = null;

        while (DateTime.UtcNow < deadline)
        {
            var remaining = deadline - DateTime.UtcNow;
            var chunk = TimeSpan.FromMilliseconds(Math.Min(10_000, Math.Max(100, remaining.TotalMilliseconds)));
            app.WaitWhileMainHandleIsMissing(chunk);

            // First preference: a top-level window with real visible area (Area > 100).
            // This filters out background/host-process windows (e.g. CEF/Electron shells)
            // that are UIA-available but have zero bounds and no Name property.
            var fromTopLevel = TryLargestTopLevelWindow(app, automation);
            if (fromTopLevel is not null && WaitUntilAvailable(fromTopLevel, TimeSpan.FromSeconds(5)))
            {
                TryForceVisible(fromTopLevel);
                LogWindowSnapshot("GetInteractiveWindow resolved (top-level)", app, automation, fromTopLevel);
                return fromTopLevel;
            }

            // Second preference: main handle window with real bounds.
            var main = TryFromMainHandle(app, automation);
            if (main is not null && WaitUntilAvailable(main, TimeSpan.FromSeconds(5)))
            {
                if (Area(main) > 100)
                {
                    // Only return the main handle as the definitive result when UIA top-level
                    // enumeration also sees windows. When AllTopLevel is empty the main handle is
                    // likely a transient loading/splash dialog (e.g. "Please wait while the
                    // application opens") that will be replaced by the real toolbar. Returning it
                    // here causes WaitUntilVisible to spam COMException for the full timeout once
                    // the dialog is destroyed. Save it as fallback and keep polling so the real
                    // toolbar — which appears in AllTopLevel once loaded — is returned instead.
                    Window[] topLevelNow;
                    try
                    {
                        topLevelNow = app.GetAllTopLevelWindows(automation);
                    }
                    catch
                    {
                        // UIA provider may time out (COMException 0x80131505) while the app is
                        // still initialising. Treat as empty — keep polling.
                        topLevelNow = [];
                    }
                    if (topLevelNow.Length > 0)
                    {
                        // Prefer the largest top-level window over the main handle.
                        // The main handle can be a transient loading window that loses its bounds
                        // before WaitUntilVisible runs, while the real toolbar is already in AllTopLevel.
                        var bestTopLevel = topLevelNow
                            .OrderByDescending(Area)
                            .FirstOrDefault(w => { try { return Area(w) > 100; } catch { return false; } });
                        var windowToReturn = (bestTopLevel is not null && Area(bestTopLevel) >= Area(main))
                            ? bestTopLevel
                            : main;
                        TryForceVisible(windowToReturn);
                        LogWindowSnapshot("GetInteractiveWindow resolved (main handle)", app, automation, windowToReturn);
                        return windowToReturn;
                    }
                }
                // Zero-area or AllTopLevel empty (transient window): keep as last-resort fallback.
                bestEffortFallback = main;
            }

            Thread.Sleep(RwConfiguration.ShortUiPoll);
        }

        // Before giving up, return the zero-bounds main handle if we found one — it's better than
        // throwing, because WaitUntilVisible will report a clearer failure message with bounds info.
        if (bestEffortFallback is not null)
        {
            TryForceVisible(bestEffortFallback);
            LogWindowSnapshot("GetInteractiveWindow fallback (zero bounds — app may not be rendering)", app, automation, bestEffortFallback);
            return bestEffortFallback;
        }

        LogWindowSnapshot("GetInteractiveWindow timed out — no window found", app, automation, null);
        throw new InvalidOperationException(
            "Could not attach UI Automation to a Read&Write window within the timeout. The process may still be starting, or the window may be blocked.");
    }

    private static Window? TryFromMainHandle(Application app, UIA3Automation automation)
    {
        try
        {
            var handle = app.MainWindowHandle;
            if (handle == IntPtr.Zero)
                return null;

            return automation.FromHandle(handle).AsWindow();
        }
        catch (TimeoutException)
        {
            // ElementFromHandle can time out while the UIA provider is still starting.
            return null;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (COMException)
        {
            return null;
        }
        catch (FlaUI.Core.Exceptions.ElementNotAvailableException)
        {
            // UIA provider not yet initialised on this window (0x80040201); retry after the next poll interval.
            return null;
        }
    }

    private static Window? TryLargestTopLevelWindow(Application app, UIA3Automation automation)
    {
        Window[] tops;
        try
        {
            tops = app.GetAllTopLevelWindows(automation);
        }
        catch
        {
            return null;
        }

        foreach (var w in tops.OrderByDescending(Area))
        {
            try
            {
                if (Area(w) > 100)
                    return w;
            }
            catch
            {
                // Window handle may be stale for a frame.
            }
        }

        return null;
    }

    private static bool WaitUntilAvailable(Window window, TimeSpan wait)
    {
        return Retry.WhileFalse(
                () =>
                {
                    try
                    {
                        return window.IsAvailable;
                    }
                    catch
                    {
                        return false;
                    }
                },
                wait,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    private static double Area(Window w)
    {
        try
        {
            var r = w.BoundingRectangle;
            return r.Width * r.Height;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// On CI agents running as Windows services (Session 0) the window is UIA-available but has zero bounds
    /// because no desktop is assigned. Calling ShowWindow(SW_RESTORE) + SetForegroundWindow nudges the OS
    /// to assign a rendering surface. This is a best-effort call — it does nothing on a true headless session.
    /// </summary>
    private static void TryForceVisible(Window window)
    {
        try
        {
            var hwnd = window.FrameworkAutomationElement.NativeWindowHandle;
            if (hwnd == IntPtr.Zero)
                return;
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
            NativeMethods.SetForegroundWindow(hwnd);
        }
        catch
        {
            // Best-effort; never fail the test setup path.
        }
    }

    private static class NativeMethods
    {
        internal const int SW_RESTORE = 9;

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);
    }

    private static void LogWindowSnapshot(string label, Application app, UIA3Automation automation, Window? selected)
    {
        try
        {
            var all = app.GetAllTopLevelWindows(automation);
            var windowList = string.Join(" | ", all.Select(w =>
            {
                try
                {
                    string name;
                    try { name = w.Name; } catch { name = "<no-name>"; }
                    return $"Name='{name}' Bounds={w.BoundingRectangle} Area={Area(w)}";
                }
                catch { return "<stale>"; }
            }));
            string selectedDesc;
            try
            {
                string selName;
                try { selName = selected?.Name ?? "<null>"; } catch { selName = "<no-name>"; }
                selectedDesc = selected is null ? "<null>" : $"Name='{selName}' Bounds={selected.BoundingRectangle}";
            }
            catch { selectedDesc = "<stale>"; }

            // Dump all ReadAndWrite processes so we can verify we're attached to the right PID.
            var allRwProcs = System.Diagnostics.Process.GetProcessesByName("ReadAndWrite");
            var procList = string.Join(" | ", allRwProcs.Select(p =>
            {
                try { return $"PID={p.Id} MWH={p.MainWindowHandle} Exited={p.HasExited}"; }
                catch { return "PID=? (stale)"; }
            }));

            NUnit.Framework.TestContext.Progress.WriteLine(
                $"[RW_E2E] {label} | TrackedPID={app.ProcessId} AppExited={app.HasExited} | Selected={selectedDesc} | AllTopLevel=[{windowList}] | AllRwProcesses=[{procList}]");
        }
        catch
        {
            // Diagnostics only; never throw.
        }
    }
}
