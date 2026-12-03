namespace YoutubeUtils.Services;

/// <summary>A video whose comments are being watched.</summary>
public sealed class WatchedVideo
{
    public string VideoId { get; init; } = "";
    public string Title { get; init; } = "";
}
