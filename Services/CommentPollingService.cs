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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var videoId = VideoIdParser.Resolve(_options.Video);

        // Interactive consent (if any) happens once, up front, outside the poll loop.
        await _tokenProvider.GetAccessTokenAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(Math.Max(1, _polling.IntervalSeconds));

        Console.WriteLine($"Watching video {videoId} for new comments every {interval.TotalSeconds:0} second(s).");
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
        var comments = await FetchAllCommentsAsync(videoId, ct);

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
            return new();
        }

        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Polled: {comments.Count} comment(s) total; {newComments.Count} new.");
        return newComments;
    }

    private async Task<List<Comment>> FetchAllCommentsAsync(string videoId, CancellationToken ct)
    {
        var threads = new List<CommentThread>();
        string? pageToken = null;

        do
        {
            var response = await _youtube.ListCommentThreadsAsync(videoId, pageToken, _options.MaxResults, ct);
            if (response.Items is { Count: > 0 })
            {
                threads.AddRange(response.Items);
            }

            pageToken = response.NextPageToken;
        }
        while (!string.IsNullOrEmpty(pageToken));

        return CommentFlattener.Flatten(threads);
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
        var body = BuildBody(newComments, videoId);

        await _email.SendAsync(subject, body, ct);
        Console.WriteLine($"  Email sent to {string.Join(", ", _notifications.Recipients)}.");
    }

    private static string BuildSubject(List<Comment> newComments, string videoId)
    {
        var noun = newComments.Count == 1 ? "comment" : "comments";
        return $"[youtube_utils] {newComments.Count} new {noun} on video {videoId}";
    }

    private static string BuildBody(List<Comment> newComments, string videoId)
    {
        var lines = new List<string>
        {
            $"New comment(s) on https://www.youtube.com/watch?v={videoId}",
            string.Empty,
        };

        var index = 0;
        foreach (var comment in newComments)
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

        return string.Join(Environment.NewLine, lines);
    }
}
