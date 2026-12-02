namespace YoutubeUtils.Models;

/// <summary>
/// Flattens comment threads into a single list of comments: each thread's
/// top-level comment followed by its replies.
/// </summary>
public static class CommentFlattener
{
    public static List<Comment> Flatten(List<CommentThread> threads)
    {
        var comments = new List<Comment>();

        foreach (var thread in threads)
        {
            if (thread.Snippet?.TopLevelComment is { } topLevel)
            {
                comments.Add(topLevel);
            }

            if (thread.Replies?.Comments is { } replies)
            {
                comments.AddRange(replies);
            }
        }

        return comments;
    }
}
