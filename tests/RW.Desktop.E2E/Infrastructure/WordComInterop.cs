using System.Runtime.InteropServices;
using FlaUI.Core.Tools;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Late-bound access to the running Microsoft Word automation server — the only view that reflects
/// the real Win32 selection and formatting, which UIA's TextPattern does not report. Binds to the
/// <strong>registered active</strong> <c>Word.Application</c>, not a specific process id, so
/// fixtures must kill stale <c>WINWORD</c> processes first.
/// </summary>
public static class WordComInterop
{
    /// <summary>
    /// How long to keep retrying a refused call. Read&amp;Write drives the same server while it
    /// speaks, so refusals are routine. Short, because callers poll.
    /// </summary>
    private static readonly TimeSpan BusyRetryTimeout = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan BusyRetryInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Runs <paramref name="body"/> against the active Word application, briefly retrying refusals.
    /// Returns <c>false</c> rather than throwing: callers poll, and during speech a transient COM
    /// fault is indistinguishable from "not yet". The retry is not selective, so a genuine
    /// "no Word running" also costs <see cref="BusyRetryTimeout"/>.
    /// </summary>
    public static bool TryUse(Action<dynamic> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        return Retry.WhileException(
            () =>
            {
                // Marshal.GetActiveObject is not available in .NET 5+; use P/Invoke instead.
                CLSIDFromProgID("Word.Application", out var clsid);
                GetActiveObject(ref clsid, IntPtr.Zero, out var obj);
                dynamic wordApp = obj;
                body(wordApp);
            },
            BusyRetryTimeout,
            BusyRetryInterval,
            throwOnTimeout: false).Success;
    }

    /// <summary>Word's <c>WdSaveOptions.wdDoNotSaveChanges</c>.</summary>
    private const int WdDoNotSaveChanges = 0;

    /// <summary>
    /// Discards the open documents and opens one blank document. A fast-mode run shares a single
    /// Word process, and each test still expects the empty document of a fresh launch.
    /// </summary>
    public static bool TryStartBlankDocument() =>
        TryUse(wordApp =>
        {
            wordApp.Documents.Close(WdDoNotSaveChanges);
            wordApp.Documents.Add();
        });

    [DllImport("ole32.dll")]
    private static extern int CLSIDFromProgID(
        [MarshalAs(UnmanagedType.LPWStr)] string lpszProgID,
        out Guid pclsid);

    [DllImport("oleaut32.dll")]
    private static extern int GetActiveObject(
        ref Guid rclsid,
        IntPtr pvReserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);
}
