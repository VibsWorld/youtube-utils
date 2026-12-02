using System.Text.Json.Serialization;

namespace YoutubeUtils.Models;

public sealed class ChannelListResponse
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("items")] public List<ChannelItem> Items { get; set; } = new();
}

public sealed class ChannelItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("snippet")] public ChannelSnippet? Snippet { get; set; }
    [JsonPropertyName("contentDetails")] public ChannelContentDetails? ContentDetails { get; set; }
}

public sealed class ChannelSnippet
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
}

public sealed class ChannelContentDetails
{
    [JsonPropertyName("relatedPlaylists")] public ChannelRelatedPlaylists? RelatedPlaylists { get; set; }
}

public sealed class ChannelRelatedPlaylists
{
    [JsonPropertyName("uploads")] public string Uploads { get; set; } = "";
}

public sealed class PlaylistItemListResponse
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("nextPageToken")] public string? NextPageToken { get; set; }
    [JsonPropertyName("items")] public List<PlaylistItem> Items { get; set; } = new();
}

public sealed class PlaylistItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("snippet")] public PlaylistItemSnippet? Snippet { get; set; }
}

public sealed class PlaylistItemSnippet
{
    [JsonPropertyName("publishedAt")] public string PublishedAt { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("channelTitle")] public string ChannelTitle { get; set; } = "";
    [JsonPropertyName("resourceId")] public ResourceId? ResourceId { get; set; }
}

public sealed class ResourceId
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("videoId")] public string VideoId { get; set; } = "";
}

public sealed class VideoListResponse
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("items")] public List<VideoItem> Items { get; set; } = new();
}

public sealed class VideoItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("statistics")] public VideoStatistics? Statistics { get; set; }
}

public sealed class VideoStatistics
{
    [JsonPropertyName("viewCount")] public string? ViewCount { get; set; }
}
