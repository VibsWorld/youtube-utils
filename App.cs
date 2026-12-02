using System.Text.Json;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Models;
using YoutubeUtils.Options;

namespace YoutubeUtils;

/// <summary>
/// Orchestrates the run: resolves the video id, pages through comment threads,
/// flattens top-level comments and replies, and prints them.
/// </summary>
public sealed class App
{
    private readonly YouTubeDataClient _youtube;
    private readonly ITokenProvider _tokenProvider;
    private readonly AppOptions _options;

    public App(YouTubeDataClient youtube, ITokenProvider tokenProvider, AppOptions options)
    {
        _youtube = youtube;
        _tokenProvider = tokenProvider;
        _options = options;
    }

    public async Task RunAsync()
    {
        var videoId = ResolveVideoId(_options.Video);

        // Acquire/refresh the token up front so the interactive browser consent
        // flow is not bounded by the Data API client's request timeout.
        await _tokenProvider.GetAccessTokenAsync();

        Console.WriteLine($"Video id : {videoId}");
        Console.WriteLine("Fetching comment threads (paged) ...");
        Console.WriteLine();

        var threads = new List<CommentThread>();
        string? pageToken = null;
        var page = 0;

        try
        {
            do
            {
                page++;
                var response = await _youtube.ListCommentThreadsAsync(videoId, pageToken, _options.MaxResults);

                if (response.Items is { Count: > 0 })
                {
                    threads.AddRange(response.Items);
                    Console.WriteLine($"  page {page}: +{response.Items.Count} thread(s), running total {threads.Count}");
                }

                pageToken = response.NextPageToken;
            }
            while (!string.IsNullOrEmpty(pageToken) && (_options.Limit <= 0 || threads.Count < _options.Limit));
        }
        catch (YouTubeApiException ex)
        {
            Console.Error.WriteLine($"YouTube API error ({ex.StatusCode}): {ex.Message}");
            if (!string.IsNullOrEmpty(ex.Reason))
            {
                Console.Error.WriteLine($"  reason: {ex.Reason}");
            }

            if (ex.Reason is "commentsDisabled")
            {
                Console.Error.WriteLine("  This video has comments disabled.");
            }
            else if (ex.StatusCode is 401 or 403)
            {
                Console.Error.WriteLine("  If access was revoked or the token is invalid, remove the 'token' section from the credentials file and re-run.");
                Console.Error.WriteLine($"  Credentials file: {_options.CredentialsPath}");
            }

            return;
        }

        if (_options.Limit > 0 && threads.Count > _options.Limit)
        {
            threads = threads.Take(_options.Limit).ToList();
        }

        var comments = Flatten(threads);
        Print(comments, videoId);

        if (!string.IsNullOrEmpty(_options.Output))
        {
            var json = JsonSerializer.Serialize(threads, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(_options.Output, json);
            Console.WriteLine();
            Console.WriteLine($"Full JSON snapshot written to {_options.Output}");
        }
    }

    private static List<Comment> Flatten(List<CommentThread> threads)
    {
        var comments = new List<Comment>();

        foreach (var thread in threads)
        {
            if (thread.Snippet?.TopLevelComment is { } topLevel)
            {
                comments.Add(topLevel);
            }

            if (thread.Replies?.Comments is { } replies)
            {
                comments.AddRange(replies);
            }
        }

        return comments;
    }

    private static void Print(List<Comment> comments, string videoId)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {comments.Count} comment(s) on video {videoId} ===");
        Console.WriteLine();

        var index = 0;
        foreach (var comment in comments)
        {
            var snippet = comment.Snippet;
            if (snippet is null)
            {
                continue;
            }

            index++;
            var indent = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : "    ↳ (reply) ";
            var text = snippet.TextDisplay.Replace("\n", "\n        ", StringComparison.Ordinal);

            Console.WriteLine($"{index,4}. {indent}[{snippet.AuthorDisplayName}] {snippet.LikeCount} likes · {snippet.PublishedAt}");
            Console.WriteLine($"        {text}");
            Console.WriteLine();
        }
    }

    private static string ResolveVideoId(string input)
    {
        input = input.Trim();

        if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            if (uri.Host.EndsWith("youtu.be", StringComparison.OrdinalIgnoreCase))
            {
                return uri.AbsolutePath.Trim('/');
            }

            if (uri.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase))
            {
                var fromQuery = ParseQueryValue(uri.Query, "v");
                if (fromQuery is not null)
                {
                    return fromQuery;
                }

                // YouTube Shorts use /shorts/<id>.
                var segment = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
                if (segment is { Length: 11 })
                {
                    return segment;
                }
            }
        }

        // Fall back to assuming a raw 11-character id.
        if (input.Length == 11 && input.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
        {
            return input;
        }

        return input;
    }

    private static string? ParseQueryValue(string query, string key)
    {
        var q = query.TrimStart('?');
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals < 0)
            {
                continue;
            }

            var k = Uri.UnescapeDataString(pair[..equals]);
            var v = Uri.UnescapeDataString(pair[(equals + 1)..]);
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return v;
            }
        }

        return null;
    }
}
