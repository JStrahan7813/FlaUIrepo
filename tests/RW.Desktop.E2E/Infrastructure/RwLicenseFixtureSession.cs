namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Copies a chosen fixture file into the requested RW path for a test, then restores original state on dispose.
/// </summary>
public sealed class RwLicenseFixtureSession : IDisposable
{
    private readonly string _destinationPath;
    private readonly string? _backupPath;
    private bool _disposed;

    private RwLicenseFixtureSession(string destinationPath, string? backupPath)
    {
        _destinationPath = destinationPath;
        _backupPath = backupPath;
    }

    public static RwLicenseFixtureSession Inject(string sourceFixturePath, string destinationPath)
    {
        if (string.IsNullOrWhiteSpace(sourceFixturePath))
            throw new ArgumentException("Source fixture path is required.", nameof(sourceFixturePath));
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("Destination path is required.", nameof(destinationPath));
        if (!File.Exists(sourceFixturePath))
            throw new FileNotFoundException("License fixture file not found.", sourceFixturePath);

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (string.IsNullOrWhiteSpace(destinationDirectory))
            throw new InvalidOperationException($"Could not resolve destination directory for {destinationPath}.");

        Directory.CreateDirectory(destinationDirectory);

        string? backupPath = null;
        if (File.Exists(destinationPath))
        {
            backupPath = destinationPath + ".e2e-backup-" + Guid.NewGuid().ToString("N") + ".bak";
            File.Copy(destinationPath, backupPath, overwrite: true);
        }

        File.Copy(sourceFixturePath, destinationPath, overwrite: true);
        return new RwLicenseFixtureSession(destinationPath, backupPath);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            if (!string.IsNullOrWhiteSpace(_backupPath) && File.Exists(_backupPath))
            {
                File.Copy(_backupPath, _destinationPath, overwrite: true);
                File.Delete(_backupPath);
                return;
            }

            if (File.Exists(_destinationPath))
                File.Delete(_destinationPath);
        }
        catch
        {
            // Best-effort cleanup; tests should report primary failures first.
        }
    }
}
