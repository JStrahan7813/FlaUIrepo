using System.Diagnostics;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// The processes a fast-mode run keeps alive between tests, held as process ids rather than
/// <see cref="FlaUI.Core.Application"/> instances: each test still gets its own
/// <see cref="AppManager"/> and its own UIA automation, and simply attaches to what is already
/// running. Nothing here is closed until <see cref="CloseAll"/> at the end of the run.
/// Not thread-safe: desktop UI runs are sequential by design.
/// </summary>
public static class RwFastSession
{
    private static readonly Dictionary<RwAppKind, int> LaunchedProcessIds = [];

    /// <summary>Records the process a test just launched, so later tests attach to it instead.</summary>
    public static void Remember(RwAppKind kind, int processId) => LaunchedProcessIds[kind] = processId;

    /// <summary>The still-running process for <paramref name="kind"/>, if this run launched one.</summary>
    public static bool TryGetLiveProcessId(RwAppKind kind, out int processId)
    {
        processId = 0;

        if (!LaunchedProcessIds.TryGetValue(kind, out var candidate))
            return false;

        if (!IsAlive(candidate))
        {
            LaunchedProcessIds.Remove(kind);
            return false;
        }

        processId = candidate;
        return true;
    }

    /// <summary>
    /// Closes everything the run kept open. Best-effort: the pipeline runs its own cleanup script
    /// between groups, so a process that refuses to die here is not left for the next run.
    /// </summary>
    public static void CloseAll()
    {
        foreach (var processId in LaunchedProcessIds.Values)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
            catch
            {
                // Already gone, or not ours to kill.
            }
        }

        LaunchedProcessIds.Clear();
    }

    private static bool IsAlive(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }
}
