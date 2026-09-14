using System.Xml.Linq;
using NUnit.Framework;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// How Read&amp;Write is configured to highlight while it speaks, read from the settings profile
/// staged in the test user's AppData.
/// </summary>
/// <param name="HighlightingMethod">
/// <c>Speech/HighlightingMethod</c>. Only <see cref="RwSpeechProfile.InDocumentHighlightingMethod"/>
/// (<c>0</c>, "Document") highlights inside the target document; the other values move the text into
/// Read&amp;Write's own Text Reader or One Word Display window, or suppress highlighting entirely.
/// </param>
/// <param name="BackColor">
/// <c>Speech/HighlightingBackColour</c> — the color of the sentence/context being read. The value is
/// a member name of Read&amp;Write's own <c>HighlightingEngine.BackColors</c> enumeration.
/// </param>
public sealed record RwSpeechProfileValues(int HighlightingMethod, string BackColor)
{
    /// <summary>
    /// Word highlight color index the sentence being read is expected to carry, or <c>null</c> when
    /// <see cref="BackColor"/> is not a color this mapping knows.
    /// </summary>
    public int? ExpectedHighlightColorIndex => RwSpeechProfile.TryMapToWordHighlightColorIndex(BackColor);

    /// <summary>True when Read&amp;Write will highlight inside the target document.</summary>
    public bool HighlightsInDocument => HighlightingMethod == RwSpeechProfile.InDocumentHighlightingMethod;

    public override string ToString() =>
        $"HighlightingMethod={HighlightingMethod}, BackColour={BackColor} "
        + $"(Word color index {ExpectedHighlightColorIndex?.ToString() ?? "unmapped"})";
}

/// <summary>
/// Reads the speech-highlighting settings staged for the test user. Which colors appear, and
/// whether the document is highlighted at all, are data — a test asserting a hard-coded color
/// would be asserting the fixture, not the product.
/// </summary>
public static class RwSpeechProfile
{
    /// <summary>
    /// <c>HighlightingEngine.HighLightingType.Document</c> — highlight inside the target document.
    /// The remaining values (TextReader, OneWordDisplay, NoDisplay) leave the document untouched.
    /// </summary>
    public const int InDocumentHighlightingMethod = 0;

    /// <summary>
    /// Read&amp;Write color name to Word <c>WdColorIndex</c>.
    /// </summary>
    /// <remarks>
    /// These are the numeric values of Read&amp;Write's <c>HighlightingEngine.BackColors</c>
    /// enumeration, which the product casts straight to <c>Word.WdColorIndex</c>
    /// (<c>MSWord_HighlightCurrentRange</c>). The names deliberately do <em>not</em> all match the
    /// Word constant of the same number — Read&amp;Write's <c>Violet</c> is Word's <c>wdPink</c>,
    /// its <c>Chartreuse</c> is Word's <c>wdBrightGreen</c> — so map by this table, never by
    /// matching color names to Word's own.
    /// </remarks>
    /// <remarks>
    /// <c>None</c> is deliberately absent: Read&amp;Write treats it as "do not highlight"
    /// (<c>MSWord_HighlightCurrentRange</c> applies <c>wdNoHighlight</c>) rather than as the color
    /// its enum value would otherwise select, so there is no color index to expect.
    /// </remarks>
    private static readonly Dictionary<string, int> BackColorToWordColorIndex =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Blue"] = 2,
            ["Turquoise"] = 3,
            ["Chartreuse"] = 4,
            ["Violet"] = 5,
            ["Red"] = 6,
            ["Yellow"] = 7,
            ["White"] = 8,
            ["DarkBlue"] = 9,
            ["Teal"] = 10,
            ["DarkGreen"] = 11,
            ["Purple"] = 12,
            ["DarkRed"] = 13,
            ["Olive"] = 14,
            ["LightGray"] = 15,
            ["Gray"] = 16,
        };

    /// <summary>
    /// Reads the staged profile's speech settings, or returns <c>null</c> when the file is absent or
    /// unreadable. Missing individual elements fall back to the product defaults.
    /// </summary>
    public static RwSpeechProfileValues? TryRead()
    {
        var path = RwConfiguration.ReadAndWriteUserSettingsPath;

        try
        {
            if (!File.Exists(path))
            {
                TestContext.Progress.WriteLine($"[RW_E2E] No staged settings profile at {path}");
                return null;
            }

            var speech = XDocument.Load(path).Root?.Element("Speech");
            if (speech is null)
            {
                TestContext.Progress.WriteLine($"[RW_E2E] Staged profile {path} has no Speech section.");
                return null;
            }

            // Element names keep Read&Write's own spelling; defaults mirror SpeechSettings.Default*.
            var values = new RwSpeechProfileValues(
                HighlightingMethod: ReadInt(speech, "HighlightingMethod", InDocumentHighlightingMethod),
                BackColor: ReadString(speech, "HighlightingBackColour", "Yellow"));

            TestContext.Progress.WriteLine($"[RW_E2E] Staged speech profile: {values}");
            return values;
        }
        catch (Exception ex)
        {
            TestContext.Progress.WriteLine($"[RW_E2E] Could not read speech settings from {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Maps a Read&amp;Write highlight color name to the Word highlight color index it produces,
    /// or <c>null</c> for an unrecognised name.
    /// </summary>
    public static int? TryMapToWordHighlightColorIndex(string? backColor) =>
        !string.IsNullOrWhiteSpace(backColor) && BackColorToWordColorIndex.TryGetValue(backColor.Trim(), out var index)
            ? index
            : null;

    private static string ReadString(XElement parent, string name, string fallback)
    {
        var value = parent.Element(name)?.Value;
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private static int ReadInt(XElement parent, string name, int fallback) =>
        int.TryParse(parent.Element(name)?.Value, out var value) ? value : fallback;

}
