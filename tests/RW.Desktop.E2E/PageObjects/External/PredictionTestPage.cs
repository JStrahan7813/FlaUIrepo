using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Encapsulates operations on the prediction test page (textarea with <c>id="prediction-input"</c>).
/// This is a focused page object that handles textarea-specific UI interactions like focusing,
/// typing, and reading the current value.
/// </summary>
public sealed class PredictionTestPage
{
    /// <summary>The textarea element in the test page.</summary>
    private readonly AutomationElement _textarea;

    /// <summary>
    /// Finds and stores a reference to the textarea element in the test page.
    /// </summary>
    /// <param name="browser">The Chrome browser window.</param>
    /// <param name="timeout">Maximum time to wait for the textarea to be found.</param>
    /// <exception cref="InvalidOperationException">Thrown if the textarea is not found.</exception>
    public PredictionTestPage(ChromeBrowser browser, TimeSpan? timeout = null)
    {
        // First try to find by aria-label="Prediction input" (UIA Name property).
        var textarea = browser.WaitForElementByName("Prediction input", timeout);
        
        // Fallback: search for Edit controls and pick the one that's on the web page,
        // not the Chrome address bar. We skip the first one (usually the address bar).
        if (textarea == null)
        {
            var editElements = browser.BrowserWindow.FindAllDescendants(
                cf => cf.ByControlType(ControlType.Edit)).ToList();
            
            // Skip the first Edit control (address bar) and use the second one (textarea on page).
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
                "Textarea with accessible name 'Prediction input' not found in the Chrome page. "
                + "Verify the test page HTML has the textarea element with aria-label='Prediction input'.");
    }

    /// <summary>
    /// Focuses the textarea and gives it keyboard focus by clicking its center.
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
    /// Types the given text into the textarea as a series of individual keystrokes.
    /// Ensures the textarea has focus first.
    /// </summary>
    /// <param name="text">The text to type.</param>
    public void Type(string text)
    {
        Focus();
        
        // Type each character individually to generate keystroke events that trigger prediction.
        foreach (var ch in text)
        {
            if (char.IsUpper(ch))
            {
                Keyboard.TypeSimultaneously(VirtualKeyShort.LSHIFT, ConvertCharToVirtualKey(ch));
            }
            else
            {
                Keyboard.Type(ConvertCharToVirtualKey(ch));
            }
            System.Threading.Thread.Sleep(50);
        }
    }

    /// <summary>
    /// Reads the current value from the textarea.
    /// </summary>
    /// <returns>The text currently in the textarea.</returns>
    public string GetValue()
    {
        // Try the Value pattern first (preferred for Edit controls).
        // But verify it's not the address bar by checking for URL-like content.
        try
        {
            var valuePattern = _textarea.Patterns.Value.PatternOrDefault;
            if (valuePattern != null)
            {
                var value = valuePattern.Value.Value ?? string.Empty;
                
                // If the value looks like a URL, it's probably the address bar, not our textarea.
                // Skip it and fall back to Name.
                if (!value.Contains("://"))
                {
                    return value;
                }
            }
        }
        catch
        {
            // Fall through to Name fallback.
        }
        
        // Fallback: try to read Name property.
        // But also check for URL content here.
        try
        {
            var name = _textarea.Name ?? string.Empty;
            
            // Skip if it looks like a URL (address bar).
            if (!name.Contains("://"))
            {
                return name;
            }
        }
        catch
        {
            // Fall through.
        }
        
        return string.Empty;
    }

    /// <summary>
    /// Presses the function key that inserts the suggestion at the given 1-based position.
    /// Re-focuses the textarea first, because the Prediction window took the foreground when it opened.
    /// </summary>
    /// <param name="functionKeyNumber">1-based position of the suggestion (F1 for the first word).</param>
    public void PressFunctionKey(int functionKeyNumber)
    {
        if (functionKeyNumber is < 1 or > 12)
            throw new ArgumentOutOfRangeException(
                nameof(functionKeyNumber), functionKeyNumber, "Only F1 to F12 are supported.");

        var key = Enum.Parse<VirtualKeyShort>($"F{functionKeyNumber}");

        Focus();
        Keyboard.Type(key);
    }

    /// <summary>
    /// Converts a character to the corresponding <see cref="VirtualKeyShort"/>.
    /// Only handles lowercase letters and common punctuation.
    /// </summary>
    private static VirtualKeyShort ConvertCharToVirtualKey(char ch)
    {
        return ch switch
        {
            'a' or 'A' => VirtualKeyShort.KEY_A,
            'b' or 'B' => VirtualKeyShort.KEY_B,
            'c' or 'C' => VirtualKeyShort.KEY_C,
            'd' or 'D' => VirtualKeyShort.KEY_D,
            'e' or 'E' => VirtualKeyShort.KEY_E,
            'f' or 'F' => VirtualKeyShort.KEY_F,
            'g' or 'G' => VirtualKeyShort.KEY_G,
            'h' or 'H' => VirtualKeyShort.KEY_H,
            'i' or 'I' => VirtualKeyShort.KEY_I,
            'j' or 'J' => VirtualKeyShort.KEY_J,
            'k' or 'K' => VirtualKeyShort.KEY_K,
            'l' or 'L' => VirtualKeyShort.KEY_L,
            'm' or 'M' => VirtualKeyShort.KEY_M,
            'n' or 'N' => VirtualKeyShort.KEY_N,
            'o' or 'O' => VirtualKeyShort.KEY_O,
            'p' or 'P' => VirtualKeyShort.KEY_P,
            'q' or 'Q' => VirtualKeyShort.KEY_Q,
            'r' or 'R' => VirtualKeyShort.KEY_R,
            's' or 'S' => VirtualKeyShort.KEY_S,
            't' or 'T' => VirtualKeyShort.KEY_T,
            'u' or 'U' => VirtualKeyShort.KEY_U,
            'v' or 'V' => VirtualKeyShort.KEY_V,
            'w' or 'W' => VirtualKeyShort.KEY_W,
            'x' or 'X' => VirtualKeyShort.KEY_X,
            'y' or 'Y' => VirtualKeyShort.KEY_Y,
            'z' or 'Z' => VirtualKeyShort.KEY_Z,
            ' ' => VirtualKeyShort.SPACE,
            _ => VirtualKeyShort.SPACE,
        };
    }
}
