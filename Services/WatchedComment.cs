using YoutubeUtils.Models;

namespace YoutubeUtils.Services;

/// <summary>A newly-seen comment together with the video it belongs to.</summary>
public sealed class WatchedComment
{
    public Comment Comment { get; init; } = null!;
    public string VideoId { get; init; } = "";
    public string VideoTitle { get; init; } = "";
}
