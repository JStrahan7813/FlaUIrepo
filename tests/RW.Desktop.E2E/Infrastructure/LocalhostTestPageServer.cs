using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RW.Desktop.E2E.Infrastructure;

/// <summary>
/// Minimal localhost HTTP server that serves one deterministic test page to the Chrome tests,
/// so they have a stable, offline target that does not depend on any external web service.
/// </summary>
/// <remarks>
/// The server binds to a random available port on <c>127.0.0.1</c> so it never conflicts
/// with other local services. The HTML page is served inline — no files on disk.
/// </remarks>
public sealed class LocalhostTestPageServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly Thread _acceptThread;
    private readonly string _pageHtml;
    private volatile bool _running;

    /// <summary>
    /// The full base URL of the served page, e.g. <c>http://127.0.0.1:49152/</c>.
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// Starts the server on a random available port on 127.0.0.1, serving <paramref name="pageHtml"/>
    /// (<see cref="PredictionPage"/> when no page is given).
    /// </summary>
    public LocalhostTestPageServer(string? pageHtml = null)
    {
        _pageHtml = pageHtml ?? PredictionPage;

        // Find a free port by binding a TcpListener, then releasing it.
        var port = GetAvailablePort();
        var prefix = $"http://127.0.0.1:{port}/";
        _listener = new HttpListener();
        _listener.Prefixes.Add(prefix);
        _listener.Start();
        BaseUrl = prefix;
        _running = true;
        _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "LocalhostTestPageServer" };
        _acceptThread.Start();
    }

    /// <summary>
    /// Stops the server and releases the listener.
    /// </summary>
    public void Dispose()
    {
        _running = false;
        try { _listener.Stop(); } catch { /* best-effort */ }
        try { _listener.Close(); } catch { /* best-effort */ }
    }

    private void AcceptLoop()
    {
        while (_running)
        {
            HttpListenerContext context;
            try
            {
                context = _listener.GetContext();
            }
            catch
            {
                // Listener was stopped or closed.
                break;
            }

            try
            {
                var response = context.Response;
                var buffer = Encoding.UTF8.GetBytes(_pageHtml);
                response.StatusCode = 200;
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = buffer.Length;
                response.OutputStream.Write(buffer, 0, buffer.Length);
                response.Close();
            }
            catch
            {
                // Client disconnected mid-write; ignore.
                try { context.Response.Close(); } catch { /* best-effort */ }
            }
        }
    }

    /// <summary>
    /// A heading and a single <c>&lt;textarea id="prediction-input"&gt;</c> that the test focuses and
    /// types into. The textarea is positioned on the right side of the window so the Read&amp;Write
    /// prediction popup cannot cover the typed text.
    /// </summary>
    public const string PredictionPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8" />
            <title>Read&amp;Write Prediction Test Page</title>
        </head>
        <body  style="text-align: right;">
            <h1>Read&amp;Write Prediction Test</h1>
            <textarea id="prediction-input" aria-label="Prediction input" style="width: 400px; height: 200px;"></textarea>
        </body>
        </html>
        """;

    /// <summary>
    /// The word on <see cref="DictionaryPage"/>. Read&amp;Write's basic dictionary is a curated word
    /// list, not a full one — it has no entry for "automation", for instance — so this has to be a
    /// word it actually defines or the panel opens on "No basic definitions found".
    /// </summary>
    public const string DictionaryWord = "computer";

    /// <summary>
    /// A heading and a paragraph holding <see cref="DictionaryWord"/> and nothing else, so selecting
    /// the paragraph selects exactly the word the Dictionary is expected to look up. The large type
    /// keeps the word wide enough to select reliably by mouse.
    /// </summary>
    public static readonly string DictionaryPage = $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8" />
            <title>Read&amp;Write Dictionary Test Page</title>
        </head>
        <body>
            <h1>Read&amp;Write Dictionary Test</h1>
            <p id="lookup-word" style="font-size: 40px; margin-top: 120px;">{{DictionaryWord}}</p>
        </body>
        </html>
        """;

    /// <summary>
    /// A heading and a single <c>&lt;textarea id="checkit-input"&gt;</c> that the test types
    /// misspelled text into, selects, and runs Check It against.
    /// </summary>
    public const string CheckItPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8" />
            <title>Read&amp;Write Check It Test Page</title>
        </head>
        <body>
            <h1>Read&amp;Write Check It Test</h1>
            <textarea id="checkit-input" aria-label="Check It input" style="width: 500px; height: 200px;"></textarea>
        </body>
        </html>
        """;

    /// <summary>
    /// Finds a free TCP port on 127.0.0.1 by binding and immediately releasing a
    /// <see cref="TcpListener"/>.
    /// </summary>
    private static int GetAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
