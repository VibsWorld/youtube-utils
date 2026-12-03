using Microsoft.Extensions.Hosting;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Models;
using YoutubeUtils.Options;

namespace YoutubeUtils.Services;

/// <summary>
/// Background service that polls a channel's uploads playlist on a fixed interval
/// and emails a notification whenever a new video appears. The first poll only
/// establishes a baseline and never emails.
/// </summary>
public sealed class ChannelPollingService : BackgroundService
{
    private readonly YouTubeDataClient _youtube;
    private readonly ITokenProvider _tokenProvider;
    private readonly IEmailSender _email;
    private readonly PollingOptions _polling;
    private readonly ChannelWatchOptions _channelWatch;
    private readonly NotificationOptions _notifications;
    private readonly EmailSettings _emailSettings;
    private readonly WatchedVideoRegistry _watchedVideos;

    private readonly HashSet<string> _knownVideoIds = new(StringComparer.Ordinal);

    private const int LatestVideoCount = 5;

    public ChannelPollingService(
        YouTubeDataClient youtube,
        ITokenProvider tokenProvider,
        IEmailSender email,
        PollingOptions polling,
        ChannelWatchOptions channelWatch,
        NotificationOptions notifications,
        EmailSettings emailSettings,
        WatchedVideoRegistry watchedVideos)
    {
        _youtube = youtube;
        _tokenProvider = tokenProvider;
        _email = email;
        _polling = polling;
        _channelWatch = channelWatch;
        _notifications = notifications;
        _emailSettings = emailSettings;
        _watchedVideos = watchedVideos;
    }

    private int FetchCount => Math.Clamp(_channelWatch.FetchCount, 1, 50);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Interactive consent (if any) happens once, up front, outside the poll loop.
        await _tokenProvider.GetAccessTokenAsync(stoppingToken);

        var (channelId, channelTitle, playlistId) = await ResolveChannelAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(Math.Max(1, _polling.IntervalSeconds));

        Console.WriteLine($"Watching channel \"{channelTitle}\" — checking the newest {FetchCount} upload(s) every {interval.TotalSeconds:0} second(s).");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine();

        var firstPoll = true;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var newVideos = await PollAsync(playlistId, firstPoll, stoppingToken);
                firstPoll = false;

                if (newVideos.Count > 0)
                {
                    await ApplyMembershipHeuristicAsync(newVideos, stoppingToken);
                    Print(newVideos);

                    var added = _watchedVideos.AddRange(
                        newVideos.Select(v => new WatchedVideo { VideoId = v.VideoId, Title = v.Title }));
                    if (added.Count > 0)
                    {
                        Console.WriteLine($"  Now watching comments on {added.Count} new video(s).");
                        Console.WriteLine();
                    }

                    await NotifyAsync(newVideos, channelTitle, channelId, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Channel poll failed: {ex.Message}");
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

    private async Task<(string channelId, string channelTitle, string playlistId)> ResolveChannelAsync(CancellationToken ct)
    {
        var response = await _youtube.GetChannelAsync(_channelWatch.ChannelId, ct);
        var item = response.Items.FirstOrDefault();
        if (item is null || string.IsNullOrWhiteSpace(item.ContentDetails?.RelatedPlaylists?.Uploads))
        {
            throw new InvalidOperationException(
                $"No channel found for '{_channelWatch.ChannelId}'. Use the full channel id (UC…), an @handle, or a username.");
        }

        return (item.Id, item.Snippet?.Title ?? _channelWatch.ChannelId, item.ContentDetails.RelatedPlaylists.Uploads);
    }

    private async Task<List<UploadedVideo>> PollAsync(string playlistId, bool firstPoll, CancellationToken ct)
    {
        var uploads = await FetchLatestUploadsAsync(playlistId, ct);

        var newVideos = new List<UploadedVideo>();
        foreach (var video in uploads)
        {
            if (string.IsNullOrEmpty(video.VideoId))
            {
                continue;
            }

            if (_knownVideoIds.Add(video.VideoId))
            {
                newVideos.Add(video);
            }
        }

        if (firstPoll)
        {
            Console.WriteLine($"Baseline established: tracking {_knownVideoIds.Count} existing upload(s).");
            PrintLatest(uploads);
            return new();
        }

        Console.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Polled: {uploads.Count} upload(s) total; {newVideos.Count} new.");
        PrintLatest(uploads);
        return newVideos;
    }

    private async Task<List<UploadedVideo>> FetchLatestUploadsAsync(string playlistId, CancellationToken ct)
    {
        var response = await _youtube.ListUploadsAsync(playlistId, FetchCount, ct);
        return response.Items
            .Where(i => i.Snippet?.ResourceId is not null && !string.IsNullOrEmpty(i.Snippet.ResourceId.VideoId))
            .Select(i => new UploadedVideo
            {
                VideoId = i.Snippet!.ResourceId!.VideoId,
                Title = i.Snippet.Title,
                PublishedAt = i.Snippet.PublishedAt,
                ChannelTitle = i.Snippet.ChannelTitle,
            })
            .ToList();
    }

    private async Task ApplyMembershipHeuristicAsync(List<UploadedVideo> videos, CancellationToken ct)
    {
        if (!_channelWatch.IncludeMembershipCheck || videos.Count == 0)
        {
            return;
        }

        try
        {
            var ids = videos.Select(v => v.VideoId).ToList();
            var response = await _youtube.GetVideosAsync(ids, ct);

            var statsById = response.Items
                .Where(i => !string.IsNullOrEmpty(i.Id))
                .ToDictionary(i => i.Id, i => i.Statistics, StringComparer.Ordinal);

            foreach (var video in videos)
            {
                if (!statsById.TryGetValue(video.VideoId, out var stats))
                {
                    // Item missing from the response — can't determine; leave null.
                    continue;
                }

                // Members-only videos hide statistics.viewCount; public videos return it (even "0").
                var hasViewCount = stats is not null && !string.IsNullOrWhiteSpace(stats.ViewCount);
                video.IsMembersOnlyLikely = !hasViewCount;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{IndianTime.Clock(DateTimeOffset.Now)}] Membership check failed (omitting access labels): {ex.Message}");
        }
    }

    private static void Print(List<UploadedVideo> videos)
    {
        foreach (var video in videos)
        {
            var access = AccessLabel(video);
            Console.WriteLine($"  [{video.Title}] {IndianTime.Humane(video.PublishedAt)}");
            Console.WriteLine($"      {AccessPrefix(access)}https://www.youtube.com/watch?v={video.VideoId}");
        }

        Console.WriteLine();
    }

    private static void PrintLatest(List<UploadedVideo> videos)
    {
        var latest = videos
            .OrderByDescending(PublishedAt)
            .Take(LatestVideoCount)
            .ToList();

        if (latest.Count == 0)
        {
            return;
        }

        Console.WriteLine($"Latest {latest.Count} upload(s) (newest first):");

        var index = 0;
        foreach (var video in latest)
        {
            index++;
            var access = AccessLabel(video);
            Console.WriteLine($"  {index}. [{video.Title}] {IndianTime.Humane(video.PublishedAt)}");
            Console.WriteLine($"        {AccessPrefix(access)}https://www.youtube.com/watch?v={video.VideoId}");
        }

        Console.WriteLine();
    }

    private static string AccessLabel(UploadedVideo video)
    {
        return video.IsMembersOnlyLikely switch
        {
            true => "members-only (likely — view count hidden)",
            false => "public",
            _ => string.Empty,
        };
    }

    private static string AccessPrefix(string access)
    {
        return string.IsNullOrEmpty(access) ? string.Empty : $"{access} — ";
    }

    private static DateTimeOffset PublishedAt(UploadedVideo video)
    {
        return DateTimeOffset.TryParse(video.PublishedAt, out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
    }

    private async Task NotifyAsync(List<UploadedVideo> videos, string channelTitle, string channelId, CancellationToken ct)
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

        var subject = BuildSubject(videos, channelTitle);
        var body = BuildBody(videos, channelTitle, channelId, _channelWatch.MaxVideosInEmail);

        await _email.SendAsync(subject, body, ct);
        Console.WriteLine($"  Email sent to {string.Join(", ", _notifications.Recipients)}.");
    }

    private static string BuildSubject(List<UploadedVideo> videos, string channelTitle)
    {
        var noun = videos.Count == 1 ? "video" : "videos";
        return $"[youtube_utils] {videos.Count} new {noun} on channel {channelTitle}";
    }

    private static string BuildBody(List<UploadedVideo> videos, string channelTitle, string channelId, int maxVideos)
    {
        var ordered = videos.OrderByDescending(PublishedAt).ToList();
        var limit = maxVideos <= 0 ? ordered.Count : Math.Min(maxVideos, ordered.Count);
        var included = ordered.Take(limit).ToList();
        var truncated = ordered.Count > limit;

        var lines = new List<string>
        {
            $"New video(s) on \"{channelTitle}\" — https://www.youtube.com/channel/{channelId}",
            string.Empty,
        };

        var index = 0;
        foreach (var video in included)
        {
            index++;
            var title = string.IsNullOrEmpty(video.Title) ? "(untitled)" : video.Title;
            var published = IndianTime.PublishedAt(video.PublishedAt);
            var access = AccessLabel(video);

            lines.Add($"{index}. {title}{(string.IsNullOrEmpty(access) ? string.Empty : $" — {access}")} — {published}");
            lines.Add($"   https://www.youtube.com/watch?v={video.VideoId}");
            lines.Add(string.Empty);
        }

        if (truncated)
        {
            lines.Add($"… and {ordered.Count - limit} more new video(s).");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
