using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using RW.Desktop.E2E.Infrastructure;

namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// Notepad document surface. Windows 11 Notepad often exposes a <see cref="ControlType.Document"/> (or pane) rather than <see cref="ControlType.Edit"/>.
/// </summary>
public sealed class NotepadDocument : RwPageBase
{
    public NotepadDocument(Window notepadWindow)
        : base(notepadWindow)
    {
    }

    /// <summary>Classic Notepad: a true edit box. May be null on Windows 11 modern Notepad.</summary>
    public TextBox? TryGetEditorAsTextBox(TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        return Retry.WhileNull(
                () => Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit))?.AsTextBox(),
                t,
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>Resolves the primary text surface (Edit, Document, or first focusable pane).</summary>
    public AutomationElement GetTextSurface(TimeSpan? timeout = null)
    {
        var t = timeout ?? RwConfiguration.DefaultUiTimeout;
        var surface = Retry.WhileNull(
                () => TryFindTextSurface(),
                t,
                RwConfiguration.ShortUiPoll)
            .Result;

        return surface ?? throw new InvalidOperationException(
            "Could not find a Notepad text surface (Edit/Document/Pane). Inspect with Accessibility Insights.");
    }

    private AutomationElement? TryFindTextSurface()
    {
        var cf = Window.Automation.ConditionFactory;
        var edit = Window.FindFirstDescendant(cf.ByControlType(ControlType.Edit));
        if (edit is not null)
            return edit;

        var document = Window.FindFirstDescendant(cf.ByControlType(ControlType.Document));
        if (document is not null)
            return document;

        // Some builds nest content under a pane group.
        return Window.FindFirstDescendant(cf.ByControlType(ControlType.Pane));
    }

    public void TypeText(string text)
    {
        Focus();
        var surface = GetTextSurface();
        surface.Focus();
        Keyboard.Type(text);
    }

    /// <summary>
    /// Moves Notepad into a fresh editing context for tests.
    /// Attempts to open a new tab/document, then clears any existing text as a fallback.
    /// </summary>
    public void PrepareFreshDocument()
    {
        Focus();
        var surface = GetTextSurface();
        surface.Focus();

        // Ask Notepad for a new tab/document (Windows 11 tabbed Notepad).
        // Best-effort: SendInput may be denied on CI agents (UIPI/security policy); clearing the
        // current document is sufficient either way.
        try
        {
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Swallow — fall through to clearing the existing document below.
        }

        // Whether a new tab opened or not, ensure the active document is blank.
        ClearActiveDocumentText();
    }

    /// <summary>Highlights the previous word from the caret (Ctrl+Shift+Left).</summary>
    public void HighlightPreviousWord()
    {
        Focus();
        var surface = GetTextSurface();
        surface.Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.LEFT);
    }

    /// <summary>
    /// Waits until the current Notepad selection equals the expected text.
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
                RwConfiguration.ShortUiPoll)
            .Result;
    }

    /// <summary>
    /// Best-effort read of the currently selected text from Notepad's text pattern.
    /// Returns null when no selection is available.
    /// </summary>
    public string? TryGetSelectedText(TimeSpan? timeout = null)
    {
        var surface = GetTextSurface(timeout);

        try
        {
            if (surface.Patterns.Text.IsSupported)
            {
                var ranges = surface.Patterns.Text.Pattern.GetSelection();
                if (ranges is { Length: > 0 })
                    return NormalizeSelectionText(ranges[0].GetText(-1));
            }
        }
        catch
        {
            // Selection APIs vary by Notepad build; fall through.
        }

        return null;
    }

    /// <summary>Selects all text in the document (e.g. a single typed word).</summary>
    public void SelectAll()
    {
        Focus();
        var surface = GetTextSurface();
        surface.Focus();

        // Prefer UIA text-range selection — does not use SendInput so works on restricted CI agents.
        try
        {
            if (surface.Patterns.Text.IsSupported)
            {
                surface.Patterns.Text.Pattern.DocumentRange.Select();
                return;
            }
        }
        catch
        {
            // Text pattern unavailable; fall through to keyboard.
        }

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
    }

    /// <summary>Clears text in the active document using UIA SetValue where available, else Ctrl+A then Delete.</summary>
    public void ClearActiveDocumentText()
    {
        Focus();
        var surface = GetTextSurface();
        surface.Focus();

        // Prefer UIA SetValue — does not use SendInput so works on restricted CI agents.
        try
        {
            if (surface.Patterns.Value.IsSupported)
            {
                surface.Patterns.Value.Pattern.SetValue(string.Empty);
                return;
            }
        }
        catch
        {
            // Value pattern unavailable; fall through to keyboard.
        }

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(VirtualKeyShort.DELETE);
    }

    /// <summary>Best-effort read for assertions (Value / Text pattern / TextBox).</summary>
    public string ReadDocumentText(TimeSpan? timeout = null)
    {
        var surface = GetTextSurface(timeout);
        var fromPatterns = TryReadTextFromPatterns(surface);
        if (!string.IsNullOrEmpty(fromPatterns))
            return fromPatterns;

        var tb = surface.AsTextBox();
        if (tb is not null)
            return tb.Text;

        return string.Empty;
    }

    private static string? TryReadTextFromPatterns(AutomationElement surface)
    {
        try
        {
            if (surface.Patterns.Value.IsSupported)
                return surface.Patterns.Value.Pattern.Value;
        }
        catch
        {
            // Pattern present but not readable on this control.
        }

        try
        {
            if (surface.Patterns.Text.IsSupported)
                return surface.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        }
        catch
        {
            // Text pattern not usable for full document on this build.
        }

        return null;
    }

    private static string? NormalizeSelectionText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        // UIA selected text commonly includes trailing CR/LF.
        return text.Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
    }
}
