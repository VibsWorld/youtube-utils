namespace YoutubeUtils.Options;

/// <summary>
/// Configures how often the background watcher polls the video for new comments.
/// Bound from the "Polling" section of appsettings.json.
/// </summary>
public sealed class PollingOptions
{
    /// <summary>Seconds to wait between polls.</summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Number of newest comment threads (order=time, newest first) to check per
    /// poll. YouTube caps a single page at 100.
    /// </summary>
    public int FetchCount { get; set; } = 50;
}

/// <summary>
/// SMTP settings used to send comment notifications. Bound from the
/// "EmailSettings" section of appsettings.json.
/// </summary>
public sealed class EmailSettings
{
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "";
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public string SmtpUsername { get; set; } = "";
    public string SmtpPassword { get; set; } = "";
    public bool EnableSsl { get; set; } = true;
}

/// <summary>
/// Controls whether comment notifications are emailed and to whom. Bound from
/// the "Notifications" section of appsettings.json.
/// </summary>
public sealed class NotificationOptions
{
    public bool Enabled { get; set; } = true;
    public List<string> Recipients { get; set; } = new();

    /// <summary>
    /// Maximum number of comments to include in a notification email body,
    /// newest first. 0 means unlimited.
    /// </summary>
    public int MaxCommentsInEmail { get; set; } = 10;
}

/// <summary>
/// Configures channel-upload watching. Bound from the "ChannelWatch" section of
/// appsettings.json (the channel can also be supplied via the --channel flag).
/// </summary>
public sealed class ChannelWatchOptions
{
    /// <summary>When true, watch the channel's uploads for new videos.</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>YouTube channel id (UC…), @handle, or legacy username.</summary>
    public string ChannelId { get; set; } = "";

    /// <summary>
    /// Number of newest uploads (order=date, newest first) to check per poll.
    /// YouTube caps a single page at 50.
    /// </summary>
    public int FetchCount { get; set; } = 10;

    /// <summary>
    /// Maximum number of new videos to include in a notification email body,
    /// newest first. 0 means unlimited.
    /// </summary>
    public int MaxVideosInEmail { get; set; } = 5;

    /// <summary>
    /// When true, classify each new upload as public vs. likely members-only
    /// using the hidden-view-count heuristic (one extra videos.list call per new batch).
    /// </summary>
    public bool IncludeMembershipCheck { get; set; } = true;
}
