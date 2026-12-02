namespace YoutubeUtils;

/// <summary>
/// Extracts a YouTube video id from a raw id, a watch URL, a youtu.be link,
/// or a Shorts URL.
/// </summary>
public static class VideoIdParser
{
    public static string Resolve(string input)
    {
        input = input.Trim();

        if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            if (uri.Host.EndsWith("youtu.be", StringComparison.OrdinalIgnoreCase))
            {
                return uri.AbsolutePath.Trim('/');
            }

            if (uri.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase))
            {
                var fromQuery = ParseQueryValue(uri.Query, "v");
                if (fromQuery is not null)
                {
                    return fromQuery;
                }

                // YouTube Shorts use /shorts/<id>.
                var segment = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
                if (segment is { Length: 11 })
                {
                    return segment;
                }
            }
        }

        // Fall back to assuming a raw 11-character id.
        if (input.Length == 11 && input.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
        {
            return input;
        }

        return input;
    }

    private static string? ParseQueryValue(string query, string key)
    {
        var q = query.TrimStart('?');
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals < 0)
            {
                continue;
            }

            var k = Uri.UnescapeDataString(pair[..equals]);
            var v = Uri.UnescapeDataString(pair[(equals + 1)..]);
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return v;
            }
        }

        return null;
    }
}
