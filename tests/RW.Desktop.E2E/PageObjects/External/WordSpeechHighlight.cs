namespace RW.Desktop.E2E.PageObjects.External;

/// <summary>
/// The Microsoft Word selection at one instant, in document character positions.
/// </summary>
/// <param name="Start">Selection start, as a character offset into the document.</param>
/// <param name="End">Selection end. Equal to <paramref name="Start"/> when nothing is selected.</param>
/// <param name="Text">Selected text, trimmed. Empty when the selection is collapsed to a caret.</param>
public sealed record WordSelectionSnapshot(int Start, int End, string Text)
{
    /// <summary>True when this is a caret rather than a selection.</summary>
    public bool IsCollapsed => Start >= End;

    public override string ToString() =>
        IsCollapsed ? $"caret at {Start}" : $"[{Start}..{End}] '{Text}'";
}

/// <summary>
/// One sample of Read&amp;Write's speech tracking inside a Word document: the highlighted
/// sentence/context and the word being spoken within it. The two layers together produce the
/// two-color effect a user sees — see <c>docs/selectors.md</c> for how the product applies them.
/// </summary>
/// <param name="ColorIndex">
/// Word <c>WdColorIndex</c> applied to the highlighted run. <c>0</c> is <c>wdNoHighlight</c>;
/// <see cref="WordSpeechHighlight.UndefinedColorIndex"/> means the run is not a single color.
/// </param>
/// <param name="Text">Text of the highlighted run, trimmed.</param>
/// <param name="Start">Start character offset of the highlighted run.</param>
/// <param name="End">End character offset of the highlighted run.</param>
/// <param name="Selection">The selection at the moment the run was read.</param>
public sealed record WordSpeechHighlight(
    int ColorIndex,
    string Text,
    int Start,
    int End,
    WordSelectionSnapshot Selection)
{
    /// <summary>Word's <c>wdUndefined</c>: the range does not have one uniform highlight color.</summary>
    public const int UndefinedColorIndex = 9999999;

    /// <summary>Word's <c>wdNoHighlight</c> / <c>wdAuto</c>: no highlight applied.</summary>
    public const int NoHighlightColorIndex = 0;

    /// <summary>
    /// True when the spoken word sits inside the highlighted sentence — the two layers agreeing,
    /// which is what makes this a coherent sample of the two-color tracking rather than a snapshot
    /// caught between two sentences.
    /// </summary>
    public bool SelectionInsideHighlight =>
        !Selection.IsCollapsed && Selection.Start >= Start && Selection.End <= End;

    public override string ToString() =>
        $"highlight color {ColorIndex} over [{Start}..{End}] '{Text}', spoken word {Selection}";
}

/// <summary>
/// What was observed while Read&amp;Write read a Word document aloud.
/// </summary>
/// <param name="SpokenWords">
/// Distinct words the tracking selection landed on, in the order they were first seen. Two or more
/// entries is the evidence that tracking <em>moved</em> rather than merely appeared.
/// </param>
/// <param name="FirstCoherentHighlight">
/// The first sample where the highlighted sentence and the spoken word agreed, or <c>null</c> if
/// none was captured.
/// </param>
/// <param name="SelectionSightings">
/// Total number of samples in which the selection was not collapsed. Distinguishes "speech never
/// started" from "speech ran but was sampled too slowly to see it move".
/// </param>
public sealed record SpeechTrackingObservation(
    IReadOnlyList<string> SpokenWords,
    WordSpeechHighlight? FirstCoherentHighlight,
    int SelectionSightings)
{
    /// <summary>Diagnostic one-liner for the console log and Allure step text.</summary>
    public override string ToString() =>
        $"{SpokenWords.Count} distinct word(s) tracked over {SelectionSightings} sighting(s)"
        + $" [{string.Join(", ", SpokenWords)}]"
        + $"; first coherent highlight: {FirstCoherentHighlight?.ToString() ?? "<none>"}";
}
