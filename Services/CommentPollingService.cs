using Microsoft.Extensions.Hosting;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Models;
using YoutubeUtils.Options;

namespace YoutubeUtils.Services;

/// <summary>
/// Background service that polls a video's comments on a fixed interval and
/// emails a notification whenever a comment appears that was not seen before.
/// The first poll only establishes a baseline and never emails.
/// </summary>
public sealed class CommentPollingService : BackgroundService
{
    private readonly YouTubeDataClient _youtube;
    private readonly ITokenProvider _tokenProvider;
    private readonly IEmailSender _email;
    private readonly AppOptions _options;
    private readonly PollingOptions _polling;
    private readonly NotificationOptions _notifications;
    private readonly EmailSettings _emailSettings;

    private readonly HashSet<string> _knownCommentIds = new(StringComparer.Ordinal);

    private const int LatestCommentCount = 5;

    public CommentPollingService(
        YouTubeDataClient youtube,
        ITokenProvider tokenProvider,
        IEmailSender email,
        AppOptions options,
        PollingOptions polling,
        NotificationOptions notifications,
        EmailSettings emailSettings)
    {
        _youtube = youtube;
        _tokenProvider = tokenProvider;
        _email = email;
        _options = options;
        _polling = polling;
        _notifications = notifications;
        _emailSettings = emailSettings;
    }

    private int FetchCount => Math.Clamp(_polling.FetchCount, 1, 100);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var videoId = VideoIdParser.Resolve(_options.Video);

        // Interactive consent (if any) happens once, up front, outside the poll loop.
        await _tokenProvider.GetAccessTokenAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(Math.Max(1, _polling.IntervalSeconds));

        Console.WriteLine($"Watching video {videoId} — checking the newest {FetchCount} comment(s) every {interval.TotalSeconds:0} second(s).");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine();

        var firstPoll = true;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var newComments = await PollAsync(videoId, firstPoll, stoppingToken);
                firstPoll = false;

                if (newComments.Count > 0)
                {
                    Print(newComments);
                    await NotifyAsync(newComments, videoId, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Poll failed: {ex.Message}");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task<List<Comment>> PollAsync(string videoId, bool firstPoll, CancellationToken ct)
    {
        var comments = await FetchLatestCommentsAsync(videoId, ct);

        var newComments = new List<Comment>();
        foreach (var comment in comments)
        {
            if (string.IsNullOrEmpty(comment.Id))
            {
                continue;
            }

            if (_knownCommentIds.Add(comment.Id))
            {
                newComments.Add(comment);
            }
        }

        if (firstPoll)
        {
            Console.WriteLine($"Baseline established: tracking {_knownCommentIds.Count} existing comment(s).");
            PrintLatest(comments);
            return new();
        }

        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Polled: {comments.Count} comment(s) total; {newComments.Count} new.");
        PrintLatest(comments);
        return newComments;
    }

    private async Task<List<Comment>> FetchLatestCommentsAsync(string videoId, CancellationToken ct)
    {
        // Only the newest FetchCount threads (order=time → newest first), not the full history.
        var response = await _youtube.ListCommentThreadsAsync(videoId, pageToken: null, FetchCount, ct);
        return CommentFlattener.Flatten(response.Items);
    }

    private void Print(List<Comment> newComments)
    {
        foreach (var comment in newComments)
        {
            var snippet = comment.Snippet;
            if (snippet is null)
            {
                continue;
            }

            var indent = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : "    ↳ (reply) ";
            var text = snippet.TextDisplay.Replace("\n", "\n      ", StringComparison.Ordinal);

            Console.WriteLine($"  {indent}[{snippet.AuthorDisplayName}] {snippet.PublishedAt}");
            Console.WriteLine($"      {text}");
        }

        Console.WriteLine();
    }

    private static void PrintLatest(List<Comment> comments)
    {
        var latest = comments
            .Where(c => c.Snippet is not null)
            .OrderByDescending(PublishedAt)
            .Take(LatestCommentCount)
            .ToList();

        if (latest.Count == 0)
        {
            return;
        }

        Console.WriteLine($"Latest {latest.Count} comment(s) (newest first):");

        var index = 0;
        foreach (var comment in latest)
        {
            var snippet = comment.Snippet!;
            index++;
            var indent = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : "    ↳ (reply) ";
            var text = snippet.TextDisplay.Replace("\n", "\n        ", StringComparison.Ordinal);

            Console.WriteLine($"  {index}. {indent}[{snippet.AuthorDisplayName}] {snippet.PublishedAt}");
            Console.WriteLine($"        {text}");
        }

        Console.WriteLine();
    }

    private static DateTimeOffset PublishedAt(Comment comment)
    {
        return comment.Snippet?.PublishedAt is { } value && DateTimeOffset.TryParse(value, out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
    }

    private async Task NotifyAsync(List<Comment> newComments, string videoId, CancellationToken ct)
    {
        if (!_notifications.Enabled)
        {
            Console.WriteLine("  Email notifications disabled — skipping email.");
            return;
        }

        if (_notifications.Recipients.Count == 0)
        {
            Console.WriteLine("  No notification recipients configured — skipping email.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_emailSettings.SmtpPassword))
        {
            Console.WriteLine("  EmailSettings.SmtpPassword is empty — skipping email.");
            return;
        }

        var subject = BuildSubject(newComments, videoId);
        var body = BuildBody(newComments, videoId, _notifications.MaxCommentsInEmail);

        await _email.SendAsync(subject, body, ct);
        Console.WriteLine($"  Email sent to {string.Join(", ", _notifications.Recipients)}.");
    }

    private static string BuildSubject(List<Comment> newComments, string videoId)
    {
        var noun = newComments.Count == 1 ? "comment" : "comments";
        return $"[youtube_utils] {newComments.Count} new {noun} on video {videoId}";
    }

    private static string BuildBody(List<Comment> newComments, string videoId, int maxComments)
    {
        var ordered = newComments.OrderByDescending(PublishedAt).ToList();
        var limit = maxComments <= 0 ? ordered.Count : Math.Min(maxComments, ordered.Count);
        var included = ordered.Take(limit).ToList();
        var truncated = ordered.Count > limit;

        var lines = new List<string>
        {
            $"New comment(s) on https://www.youtube.com/watch?v={videoId}",
            string.Empty,
        };

        var index = 0;
        foreach (var comment in included)
        {
            var snippet = comment.Snippet;
            if (snippet is null)
            {
                continue;
            }

            index++;
            var author = string.IsNullOrEmpty(snippet.AuthorDisplayName) ? "Unknown" : snippet.AuthorDisplayName;
            var published = string.IsNullOrEmpty(snippet.PublishedAt) ? "unknown time" : snippet.PublishedAt;
            var reply = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : " (reply)";

            lines.Add($"{index}. {author}{reply} — {published}");
            lines.Add($"   {snippet.TextDisplay}");
            lines.Add($"   https://www.youtube.com/watch?v={videoId}&lc={comment.Id}");
            lines.Add(string.Empty);
        }

        if (truncated)
        {
            lines.Add($"… and {ordered.Count - limit} more new comment(s).");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
