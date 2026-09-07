using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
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

    /// <summary>
    /// Polls all top-level windows of <paramref name="wordApp"/> until one contains a document
    /// pane, then returns that window. This handles the "Opening - Microsoft Word" loading phase
    /// where the initial main window HWND does not yet contain document content.
    /// </summary>
    public static Window? WaitForDocumentWindow(
        Application wordApp,
        AutomationBase automation,
        TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        return Retry.WhileNull(
            () =>
            {
                try
                {
                    return wordApp.GetAllTopLevelWindows(automation)
                        .FirstOrDefault(HasDocumentPane);
                }
                catch
                {
                    return null;
                }
            },
            t,
            RwConfiguration.ShortUiPoll).Result;
    }

    /// <summary>
    /// Searches for Word's document pane, checking both <see cref="ControlType.Document"/> and
    /// the <c>_WwG</c> window class used by some Word versions.
    /// </summary>
    public AutomationElement? TryFindDocumentPane(TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        return Retry.WhileNull(
            () =>
            {
                try
                {
                    return Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document))
                        ?? Window.FindFirstDescendant(cf => cf.ByClassName("_WwG"));
                }
                catch
                {
                    return null;
                }
            },
            t,
            RwConfiguration.ShortUiPoll).Result;
    }

    public void FocusDocumentSurface()
    {
        Focus();
        var pane = TryFindDocumentPane() ?? throw new InvalidOperationException("Word document pane not found.");
        pane.Focus();

        // UIA SetFocus() does not update the Win32 foreground window, which third-party
        // accessibility tools (including Read&Write) use to identify the active application.
        // Call SetForegroundWindow so RW can detect Word and read its selection.
        var hwnd = TryGetHwnd(Window);
        if (hwnd != IntPtr.Zero)
            SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_PASTE = 0x0302;

    /// <summary>
    /// Focuses the document surface and inserts <paramref name="text"/> via clipboard paste.
    /// <list type="number">
    ///   <item>Primary: <c>Keyboard.TypeSimultaneously(Ctrl+V)</c> — works in interactive sessions.</item>
    ///   <item>Fallback: Word COM <c>Selection.TypeText</c> — used when <c>SendInput</c> is blocked
    ///         on headless CI agents running without an interactive desktop.</item>
    /// </list>
    /// </summary>
    public void TypeText(string text)
    {
        FocusDocumentSurface();
        ClipboardHelper.SetText(text);

        try
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_V);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // SendInput is blocked in a non-interactive session (CI agent without RDP).
            // Fall back to Word's COM object model which does not use SendInput.
            if (!TryInsertTextViaCom(text))
                throw new InvalidOperationException(
                    "Could not insert text into Word: SendInput is blocked and Word COM automation is unavailable.");
            return;
        }

        // Verify the paste was received. On CI agents, Word may silently ignore SendInput
        // keystrokes due to a focus race even when no exception is thrown. Fall back to COM.
        var pasted = Retry.WhileFalse(
            () =>
            {
                try
                {
                    var pane = TryFindDocumentPane(TimeSpan.FromSeconds(1));
                    if (pane?.Patterns.Text.IsSupported == true)
                        return pane.Patterns.Text.Pattern.DocumentRange.GetText(-1)
                            .Contains(text, StringComparison.OrdinalIgnoreCase);
                }
                catch { }
                return false;
            },
            TimeSpan.FromSeconds(3),
            RwConfiguration.ShortUiPoll).Result;

        if (!pasted)
            TryInsertTextViaCom(text);
    }

    /// <summary>
    /// Focuses the document surface and types <paramref name="text"/> one character at a time as
    /// real keystrokes.
    /// </summary>
    /// <param name="text">Text to type. Keep it short — this is far slower than <see cref="TypeText"/>.</param>
    /// <param name="perCharacterDelay">
    /// Pause after each character. Defaults to <see cref="RwConfiguration.KeystrokeInterval"/>.
    /// </param>
    /// <remarks>
    /// <para>
    /// Prefer <see cref="TypeText"/> for ordinary text entry. This method exists for the one case
    /// it cannot cover: Read&amp;Write features that react to typing. Read&amp;Write watches a
    /// low-level keyboard hook (<c>WH_KEYBOARD_LL</c>) to build the word fragment it predicts from,
    /// so a clipboard paste puts text in the document without producing any suggestions. The hook
    /// does not filter injected input, so simulated keystrokes drive it exactly as a person would.
    /// </para>
    /// <para>
    /// The pause between characters is a deliberate typing cadence, not a readiness wait — there is
    /// no signal to poll for, because the prediction list is rebuilt asynchronously after each key.
    /// </para>
    /// </remarks>
    public void TypeTextWithKeystrokes(string text, TimeSpan? perCharacterDelay = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        var delay = perCharacterDelay ?? RwConfiguration.KeystrokeInterval;

        FocusDocumentSurface();

        foreach (var character in text)
        {
            Keyboard.Type(character);
            if (delay > TimeSpan.Zero)
                Thread.Sleep(delay);
        }
    }

    /// <summary>
    /// Focuses the document surface and presses a function key.
    /// </summary>
    /// <param name="functionKeyNumber">1 for <c>F1</c> through 12 for <c>F12</c>.</param>
    /// <remarks>
    /// While the Read&amp;Write Prediction window is open, Read&amp;Write's keyboard hook consumes
    /// F1–F12 and inserts the suggestion at that position, so the key never reaches Word and F1 does
    /// not open Word's Help pane. With the Prediction window closed, these keys behave normally.
    /// </remarks>
    public void PressFunctionKey(int functionKeyNumber)
    {
        if (functionKeyNumber is < 1 or > 12)
            throw new ArgumentOutOfRangeException(
                nameof(functionKeyNumber), functionKeyNumber, "Only F1 to F12 are supported.");

        var key = Enum.Parse<VirtualKeyShort>($"F{functionKeyNumber}");

        FocusDocumentSurface();
        Keyboard.Type(key);
    }

    /// <summary>
    /// Inserts text at the current Word selection via COM late-binding.
    /// Does not require an Office Interop reference; uses <c>dynamic</c> dispatch.
    /// </summary>
    private static bool TryInsertTextViaCom(string text)
    {
        try
        {
            // Marshal.GetActiveObject is not available in .NET 5+; use P/Invoke instead.
            CLSIDFromProgID("Word.Application", out var clsid);
            GetActiveObject(ref clsid, IntPtr.Zero, out var obj);
            dynamic wordApp = obj;
            wordApp.Selection.TypeText(text);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("ole32.dll")]
    private static extern int CLSIDFromProgID(
        [MarshalAs(UnmanagedType.LPWStr)] string lpszProgID,
        out Guid pclsid);

    [DllImport("oleaut32.dll")]
    private static extern int GetActiveObject(
        ref Guid rclsid,
        IntPtr pvReserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

    private static IntPtr TryGetHwnd(AutomationElement? element)
    {
        if (element is null) return IntPtr.Zero;
        try { return element.Properties.NativeWindowHandle.Value; }
        catch { return IntPtr.Zero; }
    }

    /// <summary>
    /// Returns the full text content of the open document.
    /// Tries UIA TextPattern first (supported by Word 365); falls back to
    /// Select-All + clipboard copy for versions that don't expose TextPattern.
    /// </summary>
    public string GetDocumentText()
    {
        var pane = TryFindDocumentPane(TimeSpan.FromSeconds(5))
            ?? throw new InvalidOperationException("Document pane not found.");

        // Primary: UIA TextPattern (Word 365 supports this).
        if (pane.Patterns.Text.IsSupported)
            return pane.Patterns.Text.Pattern.DocumentRange.GetText(-1);

        // Fallback: select all, copy to clipboard, read back.
        FocusDocumentSurface();
        ClipboardHelper.SetText(string.Empty); // sentinel so we can detect when Ctrl+C fires
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.HOME); // deselect

        var text = Retry.WhileNull(
            () =>
            {
                var t = ClipboardHelper.GetText();
                // Wait until the clipboard is populated with the copied content.
                // An empty document returns just a paragraph mark, which is still non-null.
                return t is not null ? t : null;
            },
            TimeSpan.FromSeconds(5),
            RwConfiguration.ShortUiPoll).Result;

        return text ?? string.Empty;
    }

    /// <summary>
    /// Selects all text in the document.
    /// Uses COM first so the real Win32 selection is set (readable by third-party tools
    /// such as Read&amp;Write). UIA TextPattern.Select() only updates the UIA layer.
    /// </summary>
    public void SelectAll()
    {
        // Focus first so Word is the Win32 foreground window before making the selection.
        // RW uses GetForegroundWindow() to identify the source application when Dictionary
        // is clicked — if Word is not foreground, RW finds nothing to look up.
        FocusDocumentSurface();

        // COM WholeStory() sets the real Win32 selection readable by RW.
        if (TrySelectAllViaCom())
            return;

        // Fallback: keyboard Ctrl+A (works when Word is foreground).
        var pane = TryFindDocumentPane(TimeSpan.FromSeconds(5));
        try
        {
            if (pane is not null && pane.Patterns.Text.IsSupported)
            {
                pane.Patterns.Text.Pattern.DocumentRange.Select();
                return;
            }
        }
        catch { }
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
    }

    private static bool TrySelectAllViaCom()
    {
        try
        {
            CLSIDFromProgID("Word.Application", out var clsid);
            GetActiveObject(ref clsid, IntPtr.Zero, out var obj);
            dynamic wordApp = obj;
            wordApp.Selection.WholeStory();
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Returns the currently selected text, trying COM first (reflects the real Win32
    /// selection) then UIA TextPattern as a fallback.
    /// </summary>
    public string? TryGetSelectedText(TimeSpan? timeout = null)
    {
        // COM reflects the real Win32 selection — same view that RW sees.
        var comText = TryGetSelectedTextViaCom();
        if (!string.IsNullOrEmpty(comText))
            return comText;

        var pane = TryFindDocumentPane(timeout ?? TimeSpan.FromSeconds(5));
        if (pane is null)
            return null;
        try
        {
            if (pane.Patterns.Text.IsSupported)
            {
                var ranges = pane.Patterns.Text.Pattern.GetSelection();
                if (ranges is { Length: > 0 })
                    return ranges[0].GetText(-1).Trim();
            }
        }
        catch { }
        return null;
    }

    private static string? TryGetSelectedTextViaCom()
    {
        try
        {
            CLSIDFromProgID("Word.Application", out var clsid);
            GetActiveObject(ref clsid, IntPtr.Zero, out var obj);
            dynamic wordApp = obj;
            string text = wordApp.Selection.Text;
            // Word appends \r to every paragraph mark; strip trailing whitespace.
            return text?.Trim('\r', '\n', ' ', '\t');
        }
        catch { return null; }
    }

    /// <summary>
    /// Polls until the current document selection equals <paramref name="expected"/> (case-insensitive).
    /// </summary>
    public bool WaitUntilSelectionEquals(string expected, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        return Retry.WhileFalse(
            () =>
            {
                var selected = TryGetSelectedText(TimeSpan.FromSeconds(2));
                return string.Equals(selected, expected, StringComparison.OrdinalIgnoreCase);
            },
            t,
            RwConfiguration.ShortUiPoll).Result;
    }

    /// <summary>
    /// Polls until the document text contains <paramref name="expected"/> (case-insensitive).
    /// Use for text that arrives asynchronously, such as a word Read&amp;Write inserts itself.
    /// </summary>
    public bool WaitUntilDocumentContains(string expected, TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        return Retry.WhileFalse(
            () =>
            {
                try
                {
                    return GetDocumentText().Contains(expected, StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            },
            t,
            RwConfiguration.ShortUiPoll).Result;
    }

    /// <summary>
    /// Returns <c>true</c> if a document pane is found within the timeout,
    /// indicating Word has opened with an active document surface.
    /// </summary>
    public bool IsDocumentReady(TimeSpan? timeout = null)
    {
        return TryFindDocumentPane(timeout) is not null;
    }

    /// <summary>
    /// Ensures a blank document is open by sending Ctrl+N if no document pane is visible.
    /// Use this when attaching to an already-running Word instance or when the /w launch
    /// flag is blocked by policy and the Start Screen is still shown.
    /// </summary>
    public void EnsureNewDocument(TimeSpan? checkTimeout = null)
    {
        var t = checkTimeout ?? RwConfiguration.DefaultUiTimeout;
        if (TryFindDocumentPane(t) is not null)
            return;

        // Pane still absent after timeout — try Ctrl+N.
        // Guard the focus call: if Word is still loading it cannot be foregrounded.
        try
        {
            Focus();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        }
        catch (InvalidOperationException)
        {
            // Window is not yet interactive; document should appear once loading completes.
        }
    }

    private static bool HasDocumentPane(Window w)
    {
        try
        {
            return w.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document)) is not null
                || w.FindFirstDescendant(cf => cf.ByClassName("_WwG")) is not null;
        }
        catch
        {
            return false;
        }
    }
}
