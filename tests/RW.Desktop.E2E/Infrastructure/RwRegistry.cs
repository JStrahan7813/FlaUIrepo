using Microsoft.Win32;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Optional helpers when UI is too slow; extend with product-specific keys as needed.
/// </summary>
public static class RwRegistry
{
    public const string ReadAndWrite12SubKey = @"SOFTWARE\WOW6432Node\Texthelp\ReadAndWrite12";
    public const string ProductCodeValueName = "ProductCode";

    public static bool TryGetString(RegistryHive hive, string subKey, string valueName, out string? value)
    {
        value = null;
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey, writable: false);
        if (key is null)
            return false;
        value = key.GetValue(valueName) as string;
        return value is not null;
    }

    public static bool TryGetReadAndWrite12ProductCode(out string? value)
    {
        return TryGetString(RegistryHive.LocalMachine, ReadAndWrite12SubKey, ProductCodeValueName, out value);
    }

    public static bool TrySetReadAndWrite12ProductCode(string productCode, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(productCode))
        {
            error = "Product code is empty.";
            return false;
        }

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(ReadAndWrite12SubKey, writable: true);
            if (key is null)
            {
                error = $"Could not open or create HKLM\\{ReadAndWrite12SubKey}.";
                return false;
            }

            key.SetValue(ProductCodeValueName, productCode.Trim(), RegistryValueKind.String);
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            error = $"Registry write denied. Run tests elevated. {ex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
