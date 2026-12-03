using Microsoft.Extensions.Hosting;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Models;
using YoutubeUtils.Options;

namespace YoutubeUtils.Services;

/// <summary>
/// Background service that polls the comments of every watched video and emails a
/// notification whenever a comment appears that was not seen before. Videos are
/// seeded from --video (or the launch prompt) and added by
/// <see cref="ChannelPollingService"/> as new uploads appear. Each video's first
/// successful poll only establishes a baseline and never emails.
/// </summary>
public sealed class CommentPollingService : BackgroundService
{
    private readonly YouTubeDataClient _youtube;
    private readonly ITokenProvider _tokenProvider;
    private readonly IEmailSender _email;
    private readonly PollingOptions _polling;
    private readonly NotificationOptions _notifications;
    private readonly EmailSettings _emailSettings;
    private readonly WatchedVideoRegistry _registry;

    private readonly HashSet<string> _knownCommentIds = new(StringComparer.Ordinal);

    private const int LatestCommentCount = 5;

    public CommentPollingService(
        YouTubeDataClient youtube,
        ITokenProvider tokenProvider,
        IEmailSender email,
        PollingOptions polling,
        NotificationOptions notifications,
        EmailSettings emailSettings,
        WatchedVideoRegistry registry)
    {
        _youtube = youtube;
        _tokenProvider = tokenProvider;
        _email = email;
        _polling = polling;
        _notifications = notifications;
        _emailSettings = emailSettings;
        _registry = registry;
    }

    private int FetchCount => Math.Clamp(_polling.FetchCount, 1, 100);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Interactive consent (if any) happens once, up front, outside the poll loop.
        await _tokenProvider.GetAccessTokenAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(Math.Max(1, _polling.IntervalSeconds));

        var count = _registry.Count;
        if (count == 0)
        {
            Console.WriteLine("Comment watcher started — waiting for videos (new channel uploads are added automatically).");
        }
        else
        {
            Console.WriteLine($"Comment watcher started — watching comments on {count} video(s).");
        }

        Console.WriteLine($"Checking the newest {FetchCount} comment(s) per video every {interval.TotalSeconds:0} second(s).");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var newComments = await PollAsync(stoppingToken);

                if (newComments.Count > 0)
                {
                    Print(newComments);
                    await NotifyAsync(newComments, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Poll failed: {ex.Message}");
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

    private async Task<List<WatchedComment>> PollAsync(CancellationToken ct)
    {
        var videos = _registry.Snapshot();

        var newComments = new List<WatchedComment>();
        var allComments = new List<WatchedComment>();

        foreach (var video in videos)
        {
            List<Comment> comments;
            try
            {
                comments = await FetchLatestCommentsAsync(video.VideoId, ct);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Failed to fetch comments for video {video.VideoId}: {ex.Message}");
                continue;
            }

            var isBaseline = !_registry.IsBaselined(video.VideoId);

            foreach (var comment in comments)
            {
                if (string.IsNullOrEmpty(comment.Id))
                {
                    continue;
                }

                var watched = new WatchedComment
                {
                    Comment = comment,
                    VideoId = video.VideoId,
                    VideoTitle = video.Title,
                };
                allComments.Add(watched);

                if (_knownCommentIds.Add(comment.Id) && !isBaseline)
                {
                    newComments.Add(watched);
                }
            }

            if (isBaseline)
            {
                Console.WriteLine($"Baseline established for video {video.VideoId}: tracking {comments.Count} existing comment(s).");
            }

            _registry.MarkBaselined(video.VideoId);
        }

        Console.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Polled {videos.Count} video(s): {allComments.Count} comment(s) total; {newComments.Count} new.");
        PrintLatest(allComments);
        return newComments;
    }

    private async Task<List<Comment>> FetchLatestCommentsAsync(string videoId, CancellationToken ct)
    {
        // Only the newest FetchCount threads (order=time → newest first), not the full history.
        var response = await _youtube.ListCommentThreadsAsync(videoId, pageToken: null, FetchCount, ct);
        return CommentFlattener.Flatten(response.Items);
    }

    private static void Print(List<WatchedComment> newComments)
    {
        foreach (var item in newComments)
        {
            var snippet = item.Comment.Snippet;
            if (snippet is null)
            {
                continue;
            }

            var indent = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : "    ↳ (reply) ";
            var text = snippet.TextDisplay.Replace("\n", "\n      ", StringComparison.Ordinal);

            Console.WriteLine($"  {indent}[{VideoLabel(item)}] {snippet.AuthorDisplayName} · {IndianTime.Humane(snippet.PublishedAt)}");
            Console.WriteLine($"      {text}");
        }

        Console.WriteLine();
    }

    private static void PrintLatest(List<WatchedComment> comments)
    {
        var latest = comments
            .Where(c => c.Comment.Snippet is not null)
            .OrderByDescending(PublishedAt)
            .Take(LatestCommentCount)
            .ToList();

        if (latest.Count == 0)
        {
            return;
        }

        Console.WriteLine($"Latest {latest.Count} comment(s) across watched videos (newest first):");

        var index = 0;
        foreach (var item in latest)
        {
            var snippet = item.Comment.Snippet!;
            index++;
            var indent = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : "    ↳ (reply) ";
            var text = snippet.TextDisplay.Replace("\n", "\n        ", StringComparison.Ordinal);

            Console.WriteLine($"  {index}. {indent}[{VideoLabel(item)}] {snippet.AuthorDisplayName} · {IndianTime.Humane(snippet.PublishedAt)}");
            Console.WriteLine($"        {text}");
        }

        Console.WriteLine();
    }

    private static string VideoLabel(WatchedComment item)
    {
        return string.IsNullOrEmpty(item.VideoTitle) ? item.VideoId : item.VideoTitle;
    }

    private static DateTimeOffset PublishedAt(WatchedComment item)
    {
        return item.Comment.Snippet?.PublishedAt is { } value && DateTimeOffset.TryParse(value, out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
    }

    private async Task NotifyAsync(List<WatchedComment> newComments, CancellationToken ct)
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

        var subject = BuildSubject(newComments);
        var body = BuildBody(newComments, _notifications.MaxCommentsInEmail);

        await _email.SendAsync(subject, body, ct);
        Console.WriteLine($"  Email sent to {string.Join(", ", _notifications.Recipients)}.");
    }

    private static string BuildSubject(List<WatchedComment> newComments)
    {
        var noun = newComments.Count == 1 ? "comment" : "comments";
        var videoCount = newComments.Select(c => c.VideoId).Distinct(StringComparer.Ordinal).Count();

        if (videoCount == 1)
        {
            var video = newComments[0];
            var label = string.IsNullOrEmpty(video.VideoTitle) ? video.VideoId : video.VideoTitle;
            return $"[youtube_utils] {newComments.Count} new {noun} on video {label}";
        }

        return $"[youtube_utils] {newComments.Count} new {noun} across {videoCount} videos";
    }

    private static string BuildBody(List<WatchedComment> newComments, int maxComments)
    {
        var ordered = newComments.OrderByDescending(PublishedAt).ToList();
        var limit = maxComments <= 0 ? ordered.Count : Math.Min(maxComments, ordered.Count);
        var included = ordered.Take(limit).ToList();
        var truncated = ordered.Count > limit;

        var lines = new List<string>();
        string? currentVideoId = null;

        var index = 0;
        foreach (var item in included)
        {
            if (!string.Equals(item.VideoId, currentVideoId, StringComparison.Ordinal))
            {
                currentVideoId = item.VideoId;
                var label = string.IsNullOrEmpty(item.VideoTitle) ? item.VideoId : item.VideoTitle;
                lines.Add($"Video: {label} — https://www.youtube.com/watch?v={item.VideoId}");
            }

            var snippet = item.Comment.Snippet;
            if (snippet is null)
            {
                continue;
            }

            index++;
            var author = string.IsNullOrEmpty(snippet.AuthorDisplayName) ? "Unknown" : snippet.AuthorDisplayName;
            var published = IndianTime.PublishedAt(snippet.PublishedAt);
            var reply = string.IsNullOrEmpty(snippet.ParentId) ? string.Empty : " (reply)";

            lines.Add($"{index}. {author}{reply} — {published}");
            lines.Add($"   {snippet.TextDisplay}");
            lines.Add($"   https://www.youtube.com/watch?v={item.VideoId}&lc={item.Comment.Id}");
            lines.Add(string.Empty);
        }

        if (truncated)
        {
            lines.Add($"… and {ordered.Count - limit} more new comment(s).");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
