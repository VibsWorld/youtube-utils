using System.Net.Http.Json;
using System.Text.Json;
using YoutubeUtils.Models;

namespace YoutubeUtils.Clients;

/// <summary>
/// Typed <see cref="HttpClient"/> for the YouTube Data API v3.
/// </summary>
public sealed class YouTubeDataClient
{
    private readonly HttpClient _http;

    public YouTubeDataClient(HttpClient http) => _http = http;

    public async Task<CommentThreadListResponse> ListCommentThreadsAsync(
        string videoId,
        string? pageToken,
        int maxResults,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            "part=snippet,replies",
            $"videoId={Uri.EscapeDataString(videoId)}",
            $"maxResults={maxResults}",
            "textFormat=plainText",
            "order=time",
        };

        if (!string.IsNullOrEmpty(pageToken))
        {
            query.Add($"pageToken={Uri.EscapeDataString(pageToken)}");
        }

        using var response = await _http.GetAsync("commentThreads?" + string.Join("&", query), ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var (message, reason) = ReadError(body);
            throw new YouTubeApiException((int)response.StatusCode, message, reason);
        }

        return await response.Content.ReadFromJsonAsync<CommentThreadListResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("YouTube returned an empty body.");
    }

    private static (string message, string? reason) ReadError(string body)
    {
        try
        {
            var error = JsonSerializer.Deserialize<YouTubeErrorResponse>(body);
            var reason = error?.Error?.Errors?.FirstOrDefault()?.Reason;
            var message = error?.Error?.Message ?? body;
            return (message, reason);
        }
        catch
        {
            return (body, null);
        }
    }
}
