using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Encapsulates operations on the Check It test page (textarea with <c>id="checkit-input"</c>,
/// served by <see cref="LocalhostTestPageServer"/> with <see cref="LocalhostTestPageServer.CheckItPage"/>).
/// </summary>
public sealed class CheckItTestPage
{
    /// <summary>The textarea element in the test page.</summary>
    private readonly AutomationElement _textarea;

    /// <summary>
    /// Finds and stores a reference to the textarea element in the test page.
    /// </summary>
    /// <param name="browser">The Chrome browser window.</param>
    /// <param name="timeout">Maximum time to wait for the textarea to be found.</param>
    /// <exception cref="InvalidOperationException">Thrown if the textarea is not found.</exception>
    public CheckItTestPage(ChromeBrowser browser, TimeSpan? timeout = null)
    {
        var textarea = browser.WaitForElementByName("Check It input", timeout);

        // Fallback: search for Edit controls and pick the one that's on the web page,
        // not the Chrome address bar. We skip the first one (usually the address bar).
        if (textarea == null)
        {
            var editElements = browser.BrowserWindow.FindAllDescendants(
                cf => cf.ByControlType(ControlType.Edit)).ToList();

            if (editElements.Count > 1)
            {
                textarea = editElements[1];
            }
            else if (editElements.Count > 0)
            {
                textarea = editElements[0];
            }
        }

        _textarea = textarea
            ?? throw new InvalidOperationException(
                "Textarea with accessible name 'Check It input' not found in the Chrome page. "
                + "Verify the test page HTML has the textarea element with aria-label='Check It input'.");
    }

    /// <summary>
    /// Focuses the textarea by clicking its centre.
    /// </summary>
    public void Focus()
    {
        var bounds = _textarea.BoundingRectangle;
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            Mouse.Click(
                new System.Drawing.Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
        }
        else
        {
            _textarea.Focus();
        }
        System.Threading.Thread.Sleep(200);
    }

    /// <summary>
    /// Clicks near the left edge of the textarea and presses Home, placing the caret at the very
    /// front of whatever text is already there.
    /// </summary>
    public void ClickAtStartOfText()
    {
        var bounds = _textarea.BoundingRectangle;
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            Mouse.Click(new System.Drawing.Point(bounds.X + 4, bounds.Y + 4));
        }
        else
        {
            _textarea.Focus();
        }
        System.Threading.Thread.Sleep(150);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.HOME);
    }

    /// <summary>
    /// Selects all text in the textarea (Ctrl+A). Assumes the textarea already has focus.
    /// </summary>
    public void SelectAll()
    {
        Keyboard.TypeSimultaneously(VirtualKeyShort.LCONTROL, VirtualKeyShort.KEY_A);
        System.Threading.Thread.Sleep(150);
    }

    /// <summary>
    /// Focuses the textarea and inserts <paramref name="text"/> via clipboard paste.
    /// </summary>
    public void TypeText(string text)
    {
        Focus();
        ClipboardHelper.SetText(text);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_V);
        System.Threading.Thread.Sleep(200);
    }

    /// <summary>
    /// Reads the current value from the textarea.
    /// </summary>
    public string GetValue()
    {
        try
        {
            var valuePattern = _textarea.Patterns.Value.PatternOrDefault;
            if (valuePattern != null)
            {
                var value = valuePattern.Value.Value ?? string.Empty;
                if (!value.Contains("://"))
                    return value;
            }
        }
        catch
        {
            // Fall through to the Name fallback.
        }

        try
        {
            var name = _textarea.Name ?? string.Empty;
            if (!name.Contains("://"))
                return name;
        }
        catch
        {
            // Fall through.
        }

        return string.Empty;
    }
}
