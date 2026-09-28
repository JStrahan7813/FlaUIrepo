using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using NUnit.Framework;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Google Chrome main window. Assumes the Read&amp;Write Desktop Support extension
/// (id: ofdopmlmgifpfkijadehmhjccbefaeec, name: 'Support for Read&amp;Write Desktop™')
/// is already installed in the Chrome profile on the test machine.
/// Inspect element names and automation IDs with Accessibility Insights when updating selectors.
/// </summary>
public sealed class ChromeBrowser : RwPageBase
{
    public ChromeBrowser(Window chromeWindow)
        : base(chromeWindow)
    {
    }

    /// <summary>
    /// The Chrome browser window. Exposed for page object construction.
    /// </summary>
    public Window BrowserWindow => Window;

    /// <summary>
    /// Finds Chrome's address bar (omnibox) in the browser chrome.
    /// </summary>
    public AutomationElement? TryFindAddressBar(TimeSpan? timeout = null)
    {
        return UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Edit),
            timeout);
    }

    /// <summary>
    /// Types <paramref name="url"/> into the omnibox and presses Enter to navigate.
    /// Uses Ctrl+L to focus the address bar so the method is safe to call even when
    /// a text field on the page has focus.
    /// </summary>
    public void NavigateTo(string url, TimeSpan? timeout = null)
    {
        Focus();

        // Ctrl+L focuses the omnibox regardless of current keyboard focus.
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_L);
        System.Threading.Thread.Sleep(300);

        var addressBar = TryFindAddressBar(timeout ?? RwConfiguration.DefaultUiTimeout)
            ?? throw new InvalidOperationException("Chrome address bar not found.");

        addressBar.Click();
        System.Threading.Thread.Sleep(100);

        // Select any existing text, then type the target URL.
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(url);
        Keyboard.Press(VirtualKeyShort.RETURN);
    }

    /// <summary>
    /// Polls Chrome's UIA tree until an element with <paramref name="name"/> appears.
    /// Use after <see cref="NavigateTo"/> to confirm a known page landmark has rendered.
    /// </summary>
    public AutomationElement? WaitForElementByName(string name, TimeSpan? timeout = null)
    {
        return UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByName(name),
            timeout ?? RwConfiguration.DefaultUiTimeout);
    }

    /// <summary>
    /// Clicks on the main web content pane to give keyboard focus to the page.
    /// Falls back to clicking in the centre of the window below the browser chrome
    /// if no <c>ControlType.Document</c> element is found.
    /// </summary>
    public void ClickContentArea()
    {
        Focus();

        var doc = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Document),
            TimeSpan.FromSeconds(5));

        if (doc is not null)
        {
            // doc.Click() internally calls GetClickablePoint() which Chrome's UIA provider may not expose.
            var docBounds = doc.BoundingRectangle;
            if (docBounds.Width > 0 && docBounds.Height > 0)
            {
                Mouse.Click(new System.Drawing.Point(docBounds.X + docBounds.Width / 2, docBounds.Y + docBounds.Height / 2));
                return;
            }
        }

        // Fallback: click ~150 px below the top of the window to land below the address bar.
        var bounds = Window.BoundingRectangle;
        Mouse.Click(new System.Drawing.Point(bounds.X + bounds.Width / 2, bounds.Y + 150));
    }

    /// <summary>
    /// Selects all text in the focused web content area (Ctrl+A).
    /// Call <see cref="ClickContentArea"/> first to ensure the web content has keyboard focus.
    /// </summary>
    public void SelectAllContent()
    {
        Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_A);
    }

    /// <summary>
    /// Opens a new Chrome tab (Ctrl+T). The new tab becomes the active tab.
    /// </summary>
    public void OpenNewTab()
    {
        Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_T);
        System.Threading.Thread.Sleep(500);
    }

    /// <summary>
    /// Closes the active Chrome tab (Ctrl+W).
    /// </summary>
    public void CloseTab()
    {
        Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_W);
        System.Threading.Thread.Sleep(500);
    }

    /// <summary>
    /// Navigates to <paramref name="url"/> and waits for an element named <paramref name="landmarkName"/> to appear.
    /// Combines <see cref="NavigateTo"/> and <see cref="WaitForElementByName"/> — the pair is always used together.
    /// </summary>
    /// <summary>
    /// Navigates to <paramref name="url"/> and waits for an element named <paramref name="landmarkName"/> to appear.
    /// </summary>
    /// <param name="url"></param>
    /// <param name="landmarkName"></param>
    /// <param name="timeout"></param>
    /// <returns></returns>
    public AutomationElement? NavigateAndWaitFor(
        string url,
        string landmarkName,
        TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;

        NavigateTo(url);

        var landmark = WaitForElementByName(landmarkName, t);
        if (landmark is not null)
            return landmark;

        TestContext.WriteLine($"Navigation to '{url}' did not reach '{landmarkName}'. Retrying once.");

        NavigateTo(url);

        return WaitForElementByName(landmarkName, t);
    }

    /// <summary>
    /// Reloads the current page (F5), waits for <paramref name="landmarkName"/> to appear, then
    /// fails fast unless the RW extension is connected (see <see cref="EnsureReadWriteExtensionConnected"/>).
    /// Use after launch to force the RW extension to re-inject its content scripts.
    /// </summary>
    public AutomationElement? ReloadAndWaitFor(string landmarkName, TimeSpan? timeout = null)
    {
        Focus();
        Keyboard.Press(VirtualKeyShort.F5);
        var landmark = WaitForElementByName(landmarkName, timeout);
        EnsureReadWriteExtensionConnected();
        return landmark;
    }

    private const string ReadWriteExtensionId = "ofdopmlmgifpfkijadehmhjccbefaeec";
    private static readonly TimeSpan NativeHostTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Throws unless Chrome is running Read&amp;Write's native messaging host. The extension starts it as
    /// soon as it runs, and without it Read&amp;Write gets no text from the page, so every feature fails.
    /// </summary>
    private static void EnsureReadWriteExtensionConnected()
    {
        var running = Retry.WhileFalse(
            () => System.Diagnostics.Process.GetProcessesByName("NativeMessagingHost").Length > 0,
            NativeHostTimeout,
            RwConfiguration.ShortUiPoll).Result;

        if (running)
            return;

        throw new InvalidOperationException(
            $"Chrome did not start the Read&Write native messaging host within {NativeHostTimeout.TotalSeconds:0}s, "
            + "so Read&Write cannot read or change this page. Check that 'Support for Read&Write Desktop' is enabled "
            + $"in chrome://extensions for Chrome profile '{RwConfiguration.ChromeProfileDirectory}'. "
            + DescribeExtensionDisableReasons());
    }

    // Best effort: Chrome's own record of why it disabled the extension. 8192 is
    // DISABLE_EXTERNAL_EXTENSION - installed by the RW installer and never approved by a user.
    private static string DescribeExtensionDisableReasons()
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Google", "Chrome", "User Data", RwConfiguration.ChromeProfileDirectory, "Secure Preferences");
            using var prefs = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));

            if (!prefs.RootElement.GetProperty("extensions").GetProperty("settings")
                    .TryGetProperty(ReadWriteExtensionId, out var extension))
                return "Chrome has no record of the extension in that profile.";

            var reasons = extension.TryGetProperty("disable_reasons", out var value) ? value.GetRawText() : "[]";
            return reasons is "[]" or "0"
                ? "Chrome lists no disable reason, so the extension is enabled but its host did not start or has exited."
                : $"Chrome disable_reasons: {reasons} (8192 = installed by another program and not yet approved).";
        }
        catch (Exception ex)
        {
            return $"(Could not read Chrome's extension state: {ex.Message})";
        }
    }

    /// <summary>
    /// Selects a single word by double-clicking the centre of <paramref name="element"/>.
    /// More reliable than a drag for one short word, where a couple of pixels either side of the
    /// bounding rectangle decide whether the first or last character is included.
    /// </summary>
    public void DoubleClickToSelectWord(AutomationElement element)
    {
        Focus();

        var r = element.BoundingRectangle;
        Mouse.DoubleClick(new System.Drawing.Point(r.X + r.Width / 2, r.Y + r.Height / 2));
        System.Threading.Thread.Sleep(300);
    }

    /// <summary>
    /// Reads the text currently selected in the web page through the document's UIA
    /// <c>TextPattern</c>. Returns <c>null</c> when Chrome exposes no document, no text pattern, or
    /// no selection — the pattern is not guaranteed, so callers must treat a null as "unknown",
    /// not as "nothing is selected".
    /// </summary>
    public string? TryGetSelectedText()
    {
        var doc = UiRetry.FindFirstDescendant(
            Window,
            cf => cf.ByControlType(ControlType.Document),
            TimeSpan.FromSeconds(5));

        if (doc is null)
            return null;

        try
        {
            var ranges = doc.Patterns.Text.PatternOrDefault?.GetSelection();
            if (ranges is null || ranges.Length == 0)
                return null;

            var text = ranges[0].GetText(-1);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Polls <see cref="TryGetSelectedText"/> until the page selection equals
    /// <paramref name="expected"/>, ignoring case and surrounding whitespace.
    /// </summary>
    public bool WaitUntilSelectionEquals(string expected, TimeSpan? timeout = null)
    {
        return Retry.WhileFalse(
            () => string.Equals(TryGetSelectedText()?.Trim(), expected, StringComparison.OrdinalIgnoreCase),
            timeout ?? RwConfiguration.DefaultUiTimeout,
            RwConfiguration.ShortUiPoll).Result;
    }

    /// <summary>
    /// Selects the text of <paramref name="element"/> by pressing and dragging the mouse across its bounding rectangle.
    /// </summary>
    public void ClickAndSelectLine(AutomationElement element)
    {
        var r = element.BoundingRectangle;
        var midY = r.Y + r.Height / 2;

        Mouse.MoveTo(r.X + 2, midY);
        System.Threading.Thread.Sleep(100);
        Mouse.Down(MouseButton.Left);
        System.Threading.Thread.Sleep(50);
        Mouse.MoveTo(r.X + r.Width - 2, midY);
        System.Threading.Thread.Sleep(50);
        Mouse.Up(MouseButton.Left);
        System.Threading.Thread.Sleep(300);
    }
}
