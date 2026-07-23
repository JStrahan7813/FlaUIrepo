using System.Runtime.InteropServices;
using System.Text;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Minimal Win32 clipboard helper. Avoids adding UseWindowsForms to the project,
/// which would cause FlaUI type name collisions (Application, Button, TextBox etc.).
/// </summary>
internal static class ClipboardHelper
{
    private const uint CF_UNICODETEXT = 13;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    /// <summary>
    /// Places <paramref name="text"/> on the Windows clipboard as Unicode text.
    /// Retries up to 5 times if another process holds the clipboard open.
    /// </summary>
    public static void SetText(string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text + '\0');
        var hMem = GlobalAlloc(GMEM_MOVEABLE, (nuint)bytes.Length);
        if (hMem == IntPtr.Zero)
            throw new InvalidOperationException(
                $"GlobalAlloc failed (error {Marshal.GetLastWin32Error()}).");

        var ptr = GlobalLock(hMem);
        if (ptr == IntPtr.Zero)
        {
            GlobalFree(hMem);
            throw new InvalidOperationException(
                $"GlobalLock failed (error {Marshal.GetLastWin32Error()}).");
        }
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        GlobalUnlock(hMem);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!OpenClipboard(IntPtr.Zero))
            {
                Thread.Sleep(10);
                continue;
            }
            try
            {
                EmptyClipboard();
                if (SetClipboardData(CF_UNICODETEXT, hMem) != IntPtr.Zero)
                    return; // clipboard now owns hMem; must not free it
            }
            finally
            {
                CloseClipboard();
            }
            Thread.Sleep(10);
        }

        GlobalFree(hMem);
        throw new InvalidOperationException("Could not open clipboard after multiple attempts.");
    }

    /// <summary>
    /// Returns the current Unicode text content of the clipboard, or <c>null</c> if the
    /// clipboard is empty, holds non-text data, or cannot be opened.
    /// </summary>
    public static string? GetText()
    {
        if (!OpenClipboard(IntPtr.Zero))
            return null;
        try
        {
            var hMem = GetClipboardData(CF_UNICODETEXT);
            if (hMem == IntPtr.Zero)
                return null;
            var ptr = GlobalLock(hMem);
            if (ptr == IntPtr.Zero)
                return null;
            try
            {
                return Marshal.PtrToStringUni(ptr);
            }
            finally
            {
                GlobalUnlock(hMem);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }
}
