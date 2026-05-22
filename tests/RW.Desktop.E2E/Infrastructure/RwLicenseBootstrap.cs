using System.Diagnostics;
using System.Text.Json;
using System.Linq;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Optional pre-launch licensing bootstrap from a file path configured by environment variable.
/// Supported formats:
/// - .reg file: imported with reg.exe
/// - text/json file: product code is extracted and written via <see cref="RwRegistry"/>
/// </summary>
public static class RwLicenseBootstrap
{
    private static readonly string[] ProductCodeKeys =
    [
        "ProductCode",
        "productCode",
        "LicenseCode",
        "licenseCode",
        "Code",
        "code",
    ];

    public static string? ApplyFromConfiguredFile()
    {
        var configuredPath = RwConfiguration.ReadAndWriteLicenseFilePath;
        if (string.IsNullOrWhiteSpace(configuredPath))
            return null;

        var licenseFile = ResolveLicenseFile(configuredPath);
        if (string.IsNullOrWhiteSpace(licenseFile))
        {
            throw new InvalidOperationException(
                $"RW_E2E_RW_LICENSE_FILE points to an invalid path: {configuredPath}. "
                + "Provide a license file path or a directory containing a .reg/.json/.txt license file.");
        }

        if (Path.GetExtension(licenseFile).Equals(".reg", StringComparison.OrdinalIgnoreCase))
        {
            ImportRegistryFile(licenseFile);
            return null;
        }

        var productCode = TryExtractProductCodeFromFile(licenseFile);
        if (string.IsNullOrWhiteSpace(productCode))
        {
            throw new InvalidOperationException(
                $"Could not extract a ProductCode from license file: {licenseFile}. "
                + "Use a .reg file or provide text/json with ProductCode.");
        }

        if (!RwRegistry.TrySetReadAndWrite12ProductCode(productCode, out var error))
        {
            throw new InvalidOperationException(
                $"Extracted ProductCode from {licenseFile}, but registry write failed. {error}");
        }

        return productCode;
    }

    private static string? ResolveLicenseFile(string configuredPath)
    {
        if (File.Exists(configuredPath))
            return configuredPath;

        if (!Directory.Exists(configuredPath))
            return null;

        // Prefer explicit .reg imports first; then structured/text product-code files.
        var preferredPatterns = new[]
        {
            "*.reg",
            "*license*.json",
            "*product*code*.json",
            "*.json",
            "*license*.txt",
            "*product*code*.txt",
            "*.txt",
        };

        foreach (var pattern in preferredPatterns)
        {
            var candidate = Directory
                .EnumerateFiles(configuredPath, pattern, SearchOption.TopDirectoryOnly)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate;
        }

        return null;
    }

    private static void ImportRegistryFile(string regFilePath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "reg.exe",
            Arguments = $"import \"{regFilePath}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start reg.exe for license import.");

        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode == 0)
            return;

        var details = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
        throw new InvalidOperationException(
            $"reg.exe import failed with exit code {process.ExitCode}. {details}");
    }

    private static string? TryExtractProductCodeFromFile(string filePath)
    {
        var content = File.ReadAllText(filePath).Trim();
        if (string.IsNullOrWhiteSpace(content))
            return null;

        if (TryExtractProductCodeFromJson(content, out var jsonCode))
            return jsonCode;

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (line.StartsWith("#", StringComparison.Ordinal)
                || line.StartsWith(";", StringComparison.Ordinal)
                || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (TryExtractProductCodeFromAssignment(line, out var assignmentCode))
                return assignmentCode;

            var token = CleanValue(line);
            if (LooksLikeProductCodeToken(token))
                return token;
        }

        return null;
    }

    private static bool TryExtractProductCodeFromJson(string json, out string? productCode)
    {
        productCode = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            foreach (var key in ProductCodeKeys)
            {
                if (!doc.RootElement.TryGetProperty(key, out var value))
                    continue;

                if (value.ValueKind != JsonValueKind.String)
                    continue;

                var candidate = CleanValue(value.GetString());
                if (!LooksLikeProductCodeToken(candidate))
                    continue;

                productCode = candidate;
                return true;
            }
        }
        catch
        {
            // Not JSON or malformed JSON.
        }

        return false;
    }

    private static bool TryExtractProductCodeFromAssignment(string line, out string? productCode)
    {
        productCode = null;

        var separatorIndex = line.IndexOf('=');
        if (separatorIndex < 0)
            separatorIndex = line.IndexOf(':');
        if (separatorIndex < 0)
            return false;

        var key = line[..separatorIndex].Trim().Trim('"');
        var value = CleanValue(line[(separatorIndex + 1)..]);
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (!ProductCodeKeys.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (!LooksLikeProductCodeToken(value))
            return false;

        productCode = value;
        return true;
    }

    private static string CleanValue(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var value = raw.Trim();
        value = value.Trim('"', '\'', ';');
        return value.Trim();
    }

    private static bool LooksLikeProductCodeToken(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        if (value.Length < 4 || value.Length > 128)
            return false;

        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
                continue;
            if (c is '-' or '_' or '.')
                continue;
            return false;
        }

        return true;
    }
}
