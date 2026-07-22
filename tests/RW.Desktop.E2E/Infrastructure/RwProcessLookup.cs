using System.Diagnostics;

namespace RW.Desktop.E2E.Infrastructure;

public static class RwProcessLookup
{
    public static bool IsRunning(string processNameWithoutExtension)
    {
        var name = processNameWithoutExtension.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(processNameWithoutExtension)
            : processNameWithoutExtension;

        return Process.GetProcessesByName(name).Length > 0;
    }

    public static void KillIfRunning(string processNameWithoutExtension)
    {
        var name = processNameWithoutExtension.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(processNameWithoutExtension)
            : processNameWithoutExtension;

        foreach (var p in Process.GetProcessesByName(name))
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
            catch
            {
                // Ignore — teardown best effort.
            }
            finally
            {
                p.Dispose();
            }
        }
    }
}
