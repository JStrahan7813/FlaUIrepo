using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.Internal;

/// <summary>
/// The two windows Screenshot Reader puts on screen: the full-screen <em>selection overlay</em> the
/// capture rectangle is dragged on, and the <em>captured-image window</em> that shows the crop while
/// Read&amp;Write reads the text it recognised out of it. Both belong to the Read&amp;Write process.
/// </summary>
/// <remarks>
/// <para>
/// Found through Win32 window enumeration, not UI Automation. That is deliberate and was learned the
/// hard way: <c>Application.GetAllTopLevelWindows</c> filters on <c>ControlType.Window</c>, and the
/// overlay is a borderless <c>WS_POPUP</c> form kept out of the taskbar, so it never appears there.
/// Win32 also keeps answering while Read&amp;Write's UI thread is blocked in the overlay's modal loop
/// or busy inside the recognition engine — which is exactly when this has to observe.
/// </para>
/// <para>
/// Nothing here could be driven through UI Automation in any case. The overlay reads raw mouse
/// messages, so the rectangle has to be drawn with real input, and the marquee is painted straight
/// onto it with no element behind it.
/// </para>
/// </remarks>
public static class ReadWriteScreenshotReader
{
    /// <summary>
    /// Caption of the selection overlay. Hard-coded in the product rather than localised, so it is
    /// the same on every locale profile.
    /// </summary>
    public const string SelectionOverlayWindowCaption = "Texthelp Screenshot Reader";

    /// <summary>
    /// Class-name prefix of a top-level Windows Forms form. Both Screenshot Reader windows are
    /// Windows Forms, while Read&amp;Write's own UI is WPF and comes through as
    /// <c>HwndWrapper[ReadAndWrite.exe;;…]</c> — including the short-lived popups it puts up around a
    /// capture, which "the window that was not there before" matches first if this is not checked.
    /// </summary>
    private const string WindowsFormsClassPrefix = "WindowsForms10.Window.";

    /// <summary>Intermediate mouse positions between the two corners of the capture rectangle.</summary>
    private const int DragSteps = 6;

    private static readonly TimeSpan DragStepInterval = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// Pause before the held-button callback runs. The marquee is painted onto the overlay in
    /// response to the last mouse message, and there is no element or property to poll for it.
    /// </summary>
    private static readonly TimeSpan MarqueePaintSettle = TimeSpan.FromMilliseconds(400);

    /// <summary>A top-level window of the Read&amp;Write process, as Win32 sees it.</summary>
    public sealed record NativeWindow(IntPtr Handle, string Caption, string ClassName, Rectangle Bounds)
    {
        public override string ToString() =>
            $"Caption='{Caption}' Class='{ClassName}' Bounds={Bounds}";
    }

    /// <summary>Handles of the Read&amp;Write windows on screen right now.</summary>
    public static HashSet<IntPtr> SnapshotWindowHandles(Application rwApp) =>
        EnumerateWindows(rwApp.ProcessId).Select(w => w.Handle).ToHashSet();

    /// <summary>
    /// Waits for the selection overlay to come up after the toolbar button was clicked.
    /// Returns <c>null</c> if it never appears.
    /// </summary>
    public static NativeWindow? WaitForSelectionOverlay(Application rwApp, TimeSpan? timeout = null)
    {
        return Retry.WhileNull(
                () => TryFindSelectionOverlay(rwApp),
                timeout ?? RwConfiguration.DefaultUiTimeout,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Polls until the selection overlay is gone, which is how Read&amp;Write acknowledges that the
    /// capture rectangle was accepted — recognition starts only once the overlay closes.
    /// </summary>
    public static bool WaitUntilSelectionOverlayClosed(Application rwApp, TimeSpan? timeout = null)
    {
        return Retry.WhileFalse(
                () => TryFindSelectionOverlay(rwApp) is null,
                timeout ?? RwConfiguration.DefaultUiTimeout,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Drags a capture rectangle over <paramref name="region"/> with real mouse input, running
    /// <paramref name="whileButtonHeld"/> while the marquee is still on screen. The button is
    /// always released, including when the callback throws.
    /// </summary>
    /// <param name="region">Screen rectangle to enclose, in pixels.</param>
    /// <param name="whileButtonHeld">
    /// Evidence capture for the one moment the marquee exists. Exceptions from it are logged, not
    /// thrown — a screenshot is never worth failing a scenario for.
    /// </param>
    public static void DragCaptureRegion(Rectangle region, Action? whileButtonHeld = null)
    {
        if (region.Width <= 0 || region.Height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(region), region, "The capture rectangle needs a positive width and height.");

        var start = new Point(region.Left, region.Top);
        var end = new Point(region.Right, region.Bottom);

        Mouse.MoveTo(start);
        Wait.UntilInputIsProcessed();
        Mouse.Down(MouseButton.Left);

        try
        {
            // Stepped rather than one jump: the overlay grows the marquee from mouse-move messages,
            // and a single move to the far corner gives it one frame to paint from.
            for (var step = 1; step <= DragSteps; step++)
            {
                Mouse.MoveTo(
                    start.X + (end.X - start.X) * step / DragSteps,
                    start.Y + (end.Y - start.Y) * step / DragSteps);
                Thread.Sleep(DragStepInterval);
            }

            Thread.Sleep(MarqueePaintSettle);

            try
            {
                whileButtonHeld?.Invoke();
            }
            catch (Exception ex)
            {
                TestContext.WriteLine($"[RW_E2E] Capture while the marquee was held failed: {ex.Message}");
            }
        }
        finally
        {
            Mouse.Up(MouseButton.Left);
        }
    }

    /// <summary>
    /// Waits for the window Read&amp;Write opens on the captured image — a Windows Forms window of the
    /// Read&amp;Write process that did not exist in <paramref name="handlesBeforeCapture"/>. Returns
    /// <c>null</c> if none appears.
    /// </summary>
    /// <remarks>
    /// The window is created lazily by the first speech highlight event, so on a machine with no
    /// voice or no audio endpoint it never appears however well the recognition went.
    /// </remarks>
    public static NativeWindow? WaitForCapturedImageWindow(
        Application rwApp,
        IReadOnlySet<IntPtr> handlesBeforeCapture,
        TimeSpan? timeout = null)
    {
        return Retry.WhileNull(
                () => EnumerateWindows(rwApp.ProcessId).FirstOrDefault(
                    w => w.ClassName.StartsWith(WindowsFormsClassPrefix, StringComparison.OrdinalIgnoreCase)
                         && !IsSelectionOverlay(w)
                         && !handlesBeforeCapture.Contains(w.Handle)),
                timeout ?? RwConfiguration.ScreenshotOcrTimeout,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Waits until the captured-image window has drawn its picture. Read&amp;Write shows the window
    /// before its first paint, so a frame taken the moment it appears can be empty.
    /// </summary>
    public static bool WaitUntilCapturedImagePainted(NativeWindow window, TimeSpan? timeout = null)
    {
        return Retry.WhileFalse(
                () => ShowsMoreThanOneColour(window.Bounds),
                timeout ?? TimeSpan.FromSeconds(2),
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Closes the captured-image window, which is also how Read&amp;Write stops reading the capture.
    /// Returns whether it was gone within <paramref name="timeout"/>.
    /// </summary>
    public static bool CloseCapturedImageWindow(IntPtr handle, TimeSpan? timeout = null)
    {
        NativeMethods.PostMessage(handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

        return Retry.WhileFalse(
                () => !NativeMethods.IsWindowVisible(handle),
                timeout ?? RwConfiguration.DefaultUiTimeout,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Closes the selection overlay if it is up. For teardown: the overlay covers every monitor and
    /// swallows all input, so one left behind blocks every test after it — and leaves Read&amp;Write
    /// sitting in a modal loop it will not exit from.
    /// </summary>
    public static void DismissSelectionOverlay(Application rwApp)
    {
        var overlay = TryFindSelectionOverlay(rwApp);
        if (overlay is null)
            return;

        TestContext.WriteLine("[RW_E2E] Screenshot Reader selection overlay still up — dismissing it.");

        // Escape is the overlay's own cancel path; it has the foreground, being modal.
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        if (WaitUntilSelectionOverlayClosed(rwApp, TimeSpan.FromSeconds(5)))
            return;

        // Escape needs input to be reaching the desktop at all, which after some failures it is not.
        NativeMethods.PostMessage(overlay.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        WaitUntilSelectionOverlayClosed(rwApp, TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Diagnostic listing of every Read&amp;Write window on screen. Worth reading on a failure here:
    /// it tells a click that did nothing apart from a window this code failed to recognise, and it
    /// shows message boxes — Screenshot Reader puts one up and gives up when Check It is switched on.
    /// </summary>
    public static string DescribeWindows(Application rwApp)
    {
        var windows = EnumerateWindows(rwApp.ProcessId).Select(w => w.ToString()).ToArray();
        return windows.Length == 0 ? "<none>" : string.Join(" | ", windows);
    }

    private static NativeWindow? TryFindSelectionOverlay(Application rwApp) =>
        EnumerateWindows(rwApp.ProcessId).FirstOrDefault(IsSelectionOverlay);

    private static bool IsSelectionOverlay(NativeWindow window) =>
        string.Equals(window.Caption, SelectionOverlayWindowCaption, StringComparison.OrdinalIgnoreCase);

    // Probes only the left half, inside the frame: the close button on the right paints before the
    // picture does, so the whole window is not one colour even when the picture is missing.
    private static bool ShowsMoreThanOneColour(Rectangle windowBounds)
    {
        var probe = Rectangle.FromLTRB(
            windowBounds.Left + 6, windowBounds.Top + 6,
            windowBounds.Left + windowBounds.Width / 2, windowBounds.Bottom - 6);

        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(AiEyes.ToPhysicalPixels(probe));
        var bitmap = capture.Bitmap;
        var first = bitmap.GetPixel(0, 0);

        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var pixel = bitmap.GetPixel(x, y);
            if (Math.Abs(pixel.R - first.R) + Math.Abs(pixel.G - first.G) + Math.Abs(pixel.B - first.B) > 96)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Visible top-level windows of <paramref name="processId"/> with a real area. The area filter
    /// drops the zero-size host windows Windows Forms and WPF both keep around.
    /// </summary>
    private static List<NativeWindow> EnumerateWindows(int processId)
    {
        var windows = new List<NativeWindow>();

        NativeMethods.EnumWindows(
            (handle, _) =>
            {
                NativeMethods.GetWindowThreadProcessId(handle, out var windowProcessId);
                if (windowProcessId != processId || !NativeMethods.IsWindowVisible(handle))
                    return true;

                if (!NativeMethods.GetWindowRect(handle, out var rect))
                    return true;

                var bounds = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                if (bounds.Width * bounds.Height <= 100)
                    return true;

                var className = ReadClassName(handle);

                // A toolbar tooltip is a visible top-level window too, and would otherwise pass for
                // the captured-image window, which is only identified by being new.
                if (className.StartsWith("tooltips_class", StringComparison.OrdinalIgnoreCase))
                    return true;

                windows.Add(new NativeWindow(handle, ReadCaption(handle), className, bounds));
                return true;
            },
            IntPtr.Zero);

        return windows;
    }

    private static string ReadCaption(IntPtr handle)
    {
        var length = NativeMethods.GetWindowTextLength(handle);
        if (length <= 0)
            return string.Empty;

        var buffer = new StringBuilder(length + 1);
        NativeMethods.GetWindowText(handle, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string ReadClassName(IntPtr handle)
    {
        var buffer = new StringBuilder(256);
        return NativeMethods.GetClassName(handle, buffer, buffer.Capacity) > 0 ? buffer.ToString() : string.Empty;
    }

    private static class NativeMethods
    {
        internal const uint WM_CLOSE = 0x0010;

        internal delegate bool EnumWindowsProc(IntPtr handle, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr handle, out int processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr handle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr handle, out RECT rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowTextLength(IntPtr handle);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowText(IntPtr handle, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetClassName(IntPtr handle, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    }
}
