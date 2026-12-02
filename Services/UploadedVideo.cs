namespace YoutubeUtils.Services;

/// <summary>
/// A single upload from a channel's uploads playlist, enriched with a best-effort
/// membership classification.
/// </summary>
public sealed class UploadedVideo
{
    public string VideoId { get; init; } = "";
    public string Title { get; init; } = "";
    public string PublishedAt { get; init; } = "";
    public string ChannelTitle { get; init; } = "";

    /// <summary>
    /// True when the video is likely members-only (statistics.viewCount is hidden);
    /// false when it looks public; null when the check was skipped or inconclusive.
    /// </summary>
    public bool? IsMembersOnlyLikely { get; set; }
}
