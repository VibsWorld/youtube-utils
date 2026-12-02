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
