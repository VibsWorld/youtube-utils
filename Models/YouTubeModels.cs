using System.Text.Json.Serialization;

namespace YoutubeUtils.Models;

public sealed class CommentThreadListResponse
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("nextPageToken")] public string? NextPageToken { get; set; }
    [JsonPropertyName("pageInfo")] public PageInfo? PageInfo { get; set; }
    [JsonPropertyName("items")] public List<CommentThread> Items { get; set; } = new();
}

public sealed class PageInfo
{
    [JsonPropertyName("totalResults")] public int TotalResults { get; set; }
    [JsonPropertyName("resultsPerPage")] public int ResultsPerPage { get; set; }
}

public sealed class CommentThread
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("snippet")] public CommentThreadSnippet? Snippet { get; set; }
    [JsonPropertyName("replies")] public CommentReplies? Replies { get; set; }
}

public sealed class CommentThreadSnippet
{
    [JsonPropertyName("videoId")] public string VideoId { get; set; } = "";
    [JsonPropertyName("topLevelComment")] public Comment? TopLevelComment { get; set; }
    [JsonPropertyName("totalReplyCount")] public int TotalReplyCount { get; set; }
    [JsonPropertyName("isPublic")] public bool IsPublic { get; set; }
}

public sealed class CommentReplies
{
    [JsonPropertyName("comments")] public List<Comment> Comments { get; set; } = new();
}

public sealed class Comment
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("etag")] public string Etag { get; set; } = "";
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("snippet")] public CommentSnippet? Snippet { get; set; }
}

public sealed class CommentSnippet
{
    [JsonPropertyName("videoId")] public string VideoId { get; set; } = "";
    [JsonPropertyName("textDisplay")] public string TextDisplay { get; set; } = "";
    [JsonPropertyName("textOriginal")] public string TextOriginal { get; set; } = "";
    [JsonPropertyName("authorDisplayName")] public string AuthorDisplayName { get; set; } = "";
    [JsonPropertyName("authorProfileImageUrl")] public string AuthorProfileImageUrl { get; set; } = "";
    [JsonPropertyName("authorChannelUrl")] public string AuthorChannelUrl { get; set; } = "";
    [JsonPropertyName("likeCount")] public int LikeCount { get; set; }
    [JsonPropertyName("publishedAt")] public string PublishedAt { get; set; } = "";
    [JsonPropertyName("updatedAt")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("parentId")] public string? ParentId { get; set; }
}

public sealed class YouTubeErrorResponse
{
    [JsonPropertyName("error")] public YouTubeError? Error { get; set; }
}

public sealed class YouTubeError
{
    [JsonPropertyName("code")] public int Code { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("errors")] public List<YouTubeErrorItem> Errors { get; set; } = new();
}

public sealed class YouTubeErrorItem
{
    [JsonPropertyName("domain")] public string Domain { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}

public sealed class YouTubeApiException : Exception
{
    public int StatusCode { get; }
    public string? Reason { get; }

    public YouTubeApiException(int statusCode, string message, string? reason = null)
        : base(message)
    {
        StatusCode = statusCode;
        Reason = reason;
    }
}
