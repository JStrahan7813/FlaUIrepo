using Allure.Net.Commons;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using NUnit.Framework;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Allure step reporting and screenshot attachments for scenarios that need sequential,
/// human-readable evidence rather than a single pass/fail.
/// </summary>
/// <remarks>
/// Every step is also written to <see cref="TestContext"/> so the console log of a filtered
/// <c>dotnet test</c> run stays as readable as the Allure report. The Allure calls require the
/// <c>[AllureNUnit]</c> attribute supplied by <see cref="Tests.RwTestBase"/>.
/// </remarks>
public static class Evidence
{
    /// <summary>Runs <paramref name="body"/> as a named Allure step.</summary>
    public static void Step(string name, Action body)
    {
        LogStep(name);
        AllureApi.Step(name, body);
    }

    /// <summary>Runs <paramref name="body"/> as a named Allure step and returns its result.</summary>
    public static T Step<T>(string name, Func<T> body)
    {
        LogStep(name);
        return AllureApi.Step(name, body);
    }

    /// <summary>Runs an asynchronous <paramref name="body"/> as a named Allure step.</summary>
    public static Task StepAsync(string name, Func<Task> body)
    {
        LogStep(name);
        return AllureApi.Step(name, body);
    }

    /// <summary>Records a step that has no body of its own (an observation or a decision).</summary>
    public static void Note(string name)
    {
        LogStep(name);
        AllureApi.Step(name);
    }

    /// <summary>
    /// Attaches a screenshot of the whole screen (or screens) that <paramref name="element"/> sits on.
    /// Use this when the evidence is the spatial relationship between two windows — a floating
    /// Read&amp;Write tool window next to the document it is acting on — which a single-window
    /// capture cannot show.
    /// </summary>
    public static void AttachScreensWithElement(
        AutomationElement element,
        string name,
        TimeSpan? delayBeforeCapture = null)
    {
        if (delayBeforeCapture is { } delay && delay > TimeSpan.Zero)
            Thread.Sleep(delay);

        Attach(name, () => Capture.ScreensWithElement(element));
    }

    /// <summary>Attaches a screenshot of the primary screen. Never throws.</summary>
    public static void AttachScreen(string name) => Attach(name, () => Capture.Screen());

    /// <summary>Attaches a screenshot of a single element or window.</summary>
    public static void AttachElement(AutomationElement element, string name)
    {
        Attach(name, () => Capture.Element(element));
    }

    private static void Attach(string name, Func<CaptureImage> capture)
    {
        try
        {
            using var image = capture();
            var path = Path.Combine(Path.GetTempPath(), $"rw-e2e-{Guid.NewGuid():N}.png");
            image.ToFile(path);
            AllureApi.AddAttachment(name, "image/png", path);
        }
        catch (Exception ex)
        {
            // Evidence is never worth failing a scenario for.
            TestContext.WriteLine($"[RW_E2E] Could not attach screenshot '{name}': {ex.Message}");
        }
    }

    private static void LogStep(string name)
    {
        TestContext.WriteLine(name);
        TestContext.Progress.WriteLine($"[RW_E2E] STEP: {name}");
    }
}
