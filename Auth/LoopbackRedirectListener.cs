using System.Net;
using System.Net.Sockets;
using System.Text;

namespace YoutubeUtils.Auth;

/// <summary>
/// A tiny loopback HTTP listener that captures the OAuth authorization code
/// Google redirects back to the local machine. Uses raw TCP so it needs no
/// URL-ACL / admin privileges and no extra dependencies.
/// </summary>
public sealed class LoopbackRedirectListener : IDisposable
{
    private readonly TcpListener _listener;

    private LoopbackRedirectListener(int port, TcpListener listener)
    {
        Port = port;
        _listener = listener;
    }

    public int Port { get; }

    public string RedirectUri => $"http://127.0.0.1:{Port}/";

    public static LoopbackRedirectListener Start()
    {
        // Probe for a free ephemeral port, then bind the real listener to it.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        return new LoopbackRedirectListener(port, listener);
    }

    public void Dispose() => Stop();

    public void Stop()
    {
        try
        {
            _listener.Stop();
        }
        catch
        {
            // Ignore: listener may already be stopped.
        }
    }

    /// <summary>
    /// Blocks until Google redirects the browser back to us, then returns the code.
    /// </summary>
    public async Task<string> WaitForCodeAsync(CancellationToken ct)
    {
        using var client = await _listener.AcceptTcpClientAsync(ct);
        using var stream = client.GetStream();

        var requestHead = await ReadRequestHeadAsync(stream, ct);
        var query = ParseQuery(requestHead);

        if (query.TryGetValue("error", out var error))
        {
            var description = query.TryGetValue("error_description", out var desc) ? desc : error;
            await WriteResponseAsync(stream, "Authorization failed", $"Authorization failed: {description}", ct);
            throw new InvalidOperationException($"Google denied authorization: {description}");
        }

        if (!query.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
        {
            await WriteResponseAsync(stream, "Authorization failed", "No authorization code was returned.", ct);
            throw new InvalidOperationException("Google returned no authorization code.");
        }

        await WriteResponseAsync(stream, "Authorization successful",
            "You can close this tab and return to the console application.", ct);

        return code;
    }

    private static async Task<string> ReadRequestHeadAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[16384];
        var head = new StringBuilder();

        while (head.Length < 16384)
        {
            var read = await stream.ReadAsync(buffer, ct);
            if (read <= 0)
            {
                break;
            }

            head.Append(Encoding.ASCII.GetString(buffer, 0, read));
            if (head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        return head.ToString();
    }

    private static Dictionary<string, string> ParseQuery(string requestHead)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var firstLine = requestHead.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? string.Empty;
        var parts = firstLine.Split(' ');
        var path = parts.Length > 1 ? parts[1] : string.Empty;

        var questionMark = path.IndexOf('?');
        if (questionMark < 0)
        {
            return result;
        }

        var query = path[(questionMark + 1)..];
        foreach (var pair in query.Split('&'))
        {
            var equals = pair.IndexOf('=');
            if (equals < 0)
            {
                result[Uri.UnescapeDataString(pair)] = string.Empty;
                continue;
            }

            var key = Uri.UnescapeDataString(pair[..equals]);
            var value = Uri.UnescapeDataString(pair[(equals + 1)..]);
            result[key] = value;
        }

        return result;
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string title, string message, CancellationToken ct)
    {
        var html =
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + title + "</title></head>" +
            "<body style=\"font-family: sans-serif; padding: 2rem; max-width: 42rem; margin: 0 auto;\">" +
            "<h2>" + title + "</h2><p>" + message + "</p></body></html>";

        var body = Encoding.UTF8.GetBytes(html);
        var header =
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: text/html; charset=utf-8\r\n" +
            "Content-Length: " + body.Length + "\r\n" +
            "Connection: close\r\n" +
            "Cache-Control: no-store\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), ct);
        await stream.WriteAsync(body, ct);
        await stream.FlushAsync(ct);
    }
}
