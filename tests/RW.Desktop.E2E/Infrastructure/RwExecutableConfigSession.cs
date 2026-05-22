namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Copies a chosen ReadAndWrite.exe.config.live to the RW install config path,
/// then restores prior state on dispose.
/// </summary>
public sealed class RwExecutableConfigSession : IDisposable
{
    private readonly string _destinationPath;
    private readonly string? _backupPath;
    private bool _disposed;

    private RwExecutableConfigSession(string destinationPath, string? backupPath)
    {
        _destinationPath = destinationPath;
        _backupPath = backupPath;
    }

    public static RwExecutableConfigSession Apply(string sourceLiveConfigPath, string destinationPath)
    {
        if (string.IsNullOrWhiteSpace(sourceLiveConfigPath))
            throw new ArgumentException("Source .config.live path is required.", nameof(sourceLiveConfigPath));
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("Destination config path is required.", nameof(destinationPath));
        if (!File.Exists(sourceLiveConfigPath))
            throw new FileNotFoundException("Source .config.live file not found.", sourceLiveConfigPath);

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

        File.Copy(sourceLiveConfigPath, destinationPath, overwrite: true);
        return new RwExecutableConfigSession(destinationPath, backupPath);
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
            // Best-effort cleanup.
        }
    }
}
