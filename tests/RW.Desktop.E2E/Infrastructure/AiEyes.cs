using System.Drawing;
using System.Drawing.Imaging;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Allure.Net.Commons;
using FlaUI.Core.AutomationElements;
using NUnit.Framework;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Vision QA via OpenAI Chat Completions (same model and message shape as <c>exampleJS/aiFunctions.ts</c>):
/// capture a FlaUI element as PNG, send it with a question, then assert the reply contains an expected substring (e.g. <c>Yes</c> or <c>No</c>).
/// Set <c>OPENAI_API_KEY</c> or <c>gptKey</c> (see <see cref="RwConfiguration.OpenAiApiKey"/>).
/// </summary>
public static class AiEyes 
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(2),
    };

    private const string ChatCompletionsUrl = "https://api.openai.com/v1/chat/completions";

    /// <summary>
    /// Captures <paramref name="element"/> as PNG and writes it under <c>tests/RW.Desktop.E2E/screenshots/</c>.
    /// Returns the full output path.
    /// </summary>
    public static string CaptureOnly(AutomationElement element, string imageFileName)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (string.IsNullOrWhiteSpace(imageFileName))
            throw new ArgumentException("Image file name is required.", nameof(imageFileName));

        try
        {
            element.Focus();
        }
        catch
        {
            // Focus is best-effort.
        }

        using var bitmap = element.Capture();
        return SaveScreenshot(bitmap, imageFileName);
    }

    /// <summary>
    /// Captures a screen rectangle and returns the full output path.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="CaptureOnly"/> this focuses nothing and needs no element, which suits the two
    /// cases it exists for: a frame taken mid-gesture, where a focus change would dismiss the very
    /// thing being photographed, and a window identified only by its native handle.
    /// </remarks>
    public static string CaptureRegionOnly(Rectangle region, string imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
            throw new ArgumentException("Image file name is required.", nameof(imageFileName));

        using var image = FlaUI.Core.Capturing.Capture.Rectangle(ToPhysicalPixels(region));
        return SaveScreenshot(image.Bitmap, imageFileName);
    }

    /// <summary>
    /// Converts a rectangle from the coordinates this process reads to the framebuffer pixels a
    /// screen capture copies. Identical at 100%; above it a DPI-unaware process is handed scaled
    /// coordinates while the capture reads raw pixels, so the picture comes from somewhere else.
    /// </summary>
    internal static Rectangle ToPhysicalPixels(Rectangle region)
    {
        var dc = NativeMethods.GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            return region;

        int logical, physical;
        try
        {
            logical = NativeMethods.GetDeviceCaps(dc, NativeMethods.HORZRES);
            physical = NativeMethods.GetDeviceCaps(dc, NativeMethods.DESKTOPHORZRES);
        }
        finally
        {
            NativeMethods.ReleaseDC(IntPtr.Zero, dc);
        }

        if (logical <= 0 || physical <= 0 || physical == logical)
            return region;

        var scale = (double)physical / logical;
        return new Rectangle(
            (int)Math.Round(region.X * scale),
            (int)Math.Round(region.Y * scale),
            (int)Math.Round(region.Width * scale),
            (int)Math.Round(region.Height * scale));
    }

    private static class NativeMethods
    {
        /// <summary>Desktop width as this process sees it, scaled by DPI virtualisation.</summary>
        internal const int HORZRES = 8;

        /// <summary>Desktop width in real framebuffer pixels, whatever this process's DPI awareness.</summary>
        internal const int DESKTOPHORZRES = 118;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern IntPtr GetDC(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        internal static extern int GetDeviceCaps(IntPtr hdc, int index);
    }

    private static string SaveScreenshot(Bitmap bitmap, string imageFileName)
    {
        var outputDir = ResolveScreenshotOutputDirectory();
        Directory.CreateDirectory(outputDir);
        var outPath = Path.Combine(outputDir, imageFileName);
        bitmap.Save(outPath, ImageFormat.Png);
        return outPath;
    }

    /// <summary>
    /// Sends a PNG (base64) to the vision model and returns the assistant message text, or <c>null</c> on failure.
    /// </summary>
    public static async Task<string?> AskAboutImageAsync(
        string imageBase64Png,
        string question,
        double temperature,
        string imageDetail,
        CancellationToken cancellationToken = default)
    {
        var apiKey = RwConfiguration.OpenAiApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        var detail = NormalizeDetail(imageDetail);
        using var doc = BuildChatCompletionDocument(imageBase64Png, question, temperature, detail);
        using var content = new StringContent(doc.RootElement.GetRawText(), Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, ChatCompletionsUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        request.Content = content;

        using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"OpenAI API returned {(int)response.StatusCode}: {body}");

        using var parsed = JsonDocument.Parse(body);
        var root = parsed.RootElement;
        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            return null;
        var first = choices[0];
        if (!first.TryGetProperty("message", out var message))
            return null;
        if (!message.TryGetProperty("content", out var contentEl))
            return null;
        return contentEl.GetString();
    }

    /// <summary>
    /// Captures <paramref name="element"/> as PNG, writes <paramref name="imageFileName"/> under
    /// <c>tests/RW.Desktop.E2E/screenshots/</c> for manual review.
    /// Then asks the vision model <paramref name="prompt"/> and asserts the response contains <paramref name="responseMustContain"/> (e.g. <c>Yes</c>).
    /// </summary>
    public static Task CheckAsync(
        AutomationElement element,
        string prompt,
        string responseMustContain,
        string imageFileName,
        double temperature,
        string imageDetail,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (string.IsNullOrWhiteSpace(imageFileName))
            throw new ArgumentException("Image file name is required.", nameof(imageFileName));

        RequireApiKeyOrStop();

        return CheckCapturedAsync(
            CaptureOnly(element, imageFileName), prompt, responseMustContain, temperature, imageDetail, cancellationToken);
    }

    /// <summary>
    /// Same check as <see cref="CheckAsync"/>, but on a PNG already written by <see cref="CaptureOnly"/>.
    /// Use it when the moment worth photographing cannot wait for the request: a frame taken while
    /// speech is in flight would be stale by the time the model answered.
    /// </summary>
    public static async Task CheckCapturedAsync(
        string imagePath,
        string prompt,
        string responseMustContain,
        double temperature,
        string imageDetail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            throw new ArgumentException("Image path is required.", nameof(imagePath));
        if (string.IsNullOrWhiteSpace(prompt))
            throw new ArgumentException("Prompt is required.", nameof(prompt));

        RequireApiKeyOrStop();

        var pngBytes = await File.ReadAllBytesAsync(imagePath, cancellationToken).ConfigureAwait(false);
        var imageFileName = Path.GetFileName(imagePath);

        try { AllureApi.AddAttachment(imageFileName, "image/png", imagePath); }
        catch { /* Allure not available in all run contexts */ }

        // Full-screen evidence before the AI call, so crash dialogs/overlays outside the region are visible in Allure.
        Evidence.AttachScreen($"Full screen before AI check: {imageFileName}");

        var imageBase64 = Convert.ToBase64String(pngBytes);
        if (imageBase64.Length < 100)
        {
            throw new InvalidOperationException(
                "aiEyesCheck: screenshot produced empty or tiny image; check element visibility and bounding rectangle.");
        }

        TestContext.WriteLine($"[AiEyes] Asking about {imageFileName}: {prompt}");

        var aiResponse = await AskAboutImageAsync(imageBase64, prompt, temperature, imageDetail, cancellationToken)
            .ConfigureAwait(false);

        TestContext.WriteLine($"[AiEyes] AI response: {aiResponse ?? "(null)"}");

        if (string.IsNullOrWhiteSpace(aiResponse))
            Assert.Fail("AI response was empty or API key was missing.");

        Assert.That(aiResponse, Does.Contain(responseMustContain));
    }

    /// <summary>
    /// Fails — or ignores, when <see cref="RwConfiguration.RequireAiKey"/> is off — before any
    /// request is attempted without a key.
    /// </summary>
    private static void RequireApiKeyOrStop()
    {
        if (!string.IsNullOrWhiteSpace(RwConfiguration.OpenAiApiKey))
            return;

        const string msg = "OpenAI API key not set. Set gptKey or OPENAI_API_KEY (Windows user/machine env is supported).";
        if (RwConfiguration.RequireAiKey)
            Assert.Fail(msg);
        else
            Assert.Ignore(msg);
    }

    private static string NormalizeDetail(string imageDetail)
    {
        if (imageDetail.Equals("low", StringComparison.OrdinalIgnoreCase)
            || imageDetail.Equals("high", StringComparison.OrdinalIgnoreCase)
            || imageDetail.Equals("auto", StringComparison.OrdinalIgnoreCase))
            return imageDetail.ToLowerInvariant();
        return "high";
    }

    private static JsonDocument BuildChatCompletionDocument(
        string imageBase64Png,
        string question,
        double temperature,
        string detail)
    {
        var systemText =
            "You are a QA vision assistant. The user message includes a PNG image (base64). You must analyze that image and answer the question. When asked yes/no, start your answer with Yes or No. Never claim you cannot see the image if a valid image was provided.";

        using var buffer = new MemoryStream(512 + imageBase64Png.Length);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("model", "gpt-4o-mini");
            writer.WriteNumber("temperature", temperature);
            writer.WriteNumber("max_tokens", 1500);
            writer.WritePropertyName("messages");
            writer.WriteStartArray();

            writer.WriteStartObject();
            writer.WriteString("role", "system");
            writer.WriteString("content", systemText);
            writer.WriteEndObject();

            writer.WriteStartObject();
            writer.WriteString("role", "user");
            writer.WritePropertyName("content");
            writer.WriteStartArray();

            writer.WriteStartObject();
            writer.WriteString("type", "text");
            writer.WriteString("text", question);
            writer.WriteEndObject();

            writer.WriteStartObject();
            writer.WriteString("type", "image_url");
            writer.WritePropertyName("image_url");
            writer.WriteStartObject();
            writer.WriteString("detail", detail);
            writer.WriteString("url", "data:image/png;base64," + imageBase64Png);
            writer.WriteEndObject();
            writer.WriteEndObject();

            writer.WriteEndArray();
            writer.WriteEndObject();

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(buffer.ToArray());
    }

    private static string ResolveScreenshotOutputDirectory()
    {
        try
        {
            // AppContext.BaseDirectory is typically tests/RW.Desktop.E2E/bin/<Config>/net8.0-windows/
            // so three parents reaches tests/RW.Desktop.E2E.
            var projectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
            return Path.Combine(projectDir, "screenshots");
        }
        catch
        {
            return Path.Combine(AppContext.BaseDirectory, "screenshots");
        }
    }
}
