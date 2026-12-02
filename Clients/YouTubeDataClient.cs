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

    public Task<CommentThreadListResponse> ListCommentThreadsAsync(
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

        return GetAsync<CommentThreadListResponse>("commentThreads?" + string.Join("&", query), ct);
    }

    public Task<ChannelListResponse> GetChannelAsync(string identifier, CancellationToken ct = default)
    {
        return GetAsync<ChannelListResponse>($"channels?part=snippet,contentDetails&{BuildChannelFilter(identifier)}", ct);
    }

    public Task<PlaylistItemListResponse> ListUploadsAsync(
        string playlistId,
        int maxResults,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            "part=snippet",
            $"playlistId={Uri.EscapeDataString(playlistId)}",
            $"maxResults={maxResults}",
            "order=date",
        };

        return GetAsync<PlaylistItemListResponse>("playlistItems?" + string.Join("&", query), ct);
    }

    public Task<VideoListResponse> GetVideosAsync(IReadOnlyList<string> videoIds, CancellationToken ct = default)
    {
        var ids = string.Join(",", videoIds.Select(Uri.EscapeDataString));
        return GetAsync<VideoListResponse>($"videos?part=statistics&id={ids}", ct);
    }

    private async Task<T> GetAsync<T>(string resourceAndQuery, CancellationToken ct)
        where T : class
    {
        using var response = await _http.GetAsync(resourceAndQuery, ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var (message, reason) = ReadError(body);
            throw new YouTubeApiException((int)response.StatusCode, message, reason);
        }

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("YouTube returned an empty body.");
    }

    private static string BuildChannelFilter(string identifier)
    {
        identifier = identifier.Trim();

        if (identifier.StartsWith("UC", StringComparison.Ordinal) && identifier.Length == 24)
        {
            return "id=" + Uri.EscapeDataString(identifier);
        }

        // @handle or username — the API accepts the handle with or without the '@' prefix.
        return "forHandle=" + Uri.EscapeDataString(identifier);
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
