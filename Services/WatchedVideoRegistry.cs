namespace YoutubeUtils.Services;

/// <summary>
/// Thread-safe registry of the videos whose comments are being watched. It is
/// seeded from --video (or the launch prompt) and grown by
/// <see cref="ChannelPollingService"/> as it detects new uploads.
/// </summary>
public sealed class WatchedVideoRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, WatchedVideo> _videos = new(StringComparer.Ordinal);
    private readonly HashSet<string> _baselined = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds videos, ignoring ids that are already tracked. Returns the newly-added entries.
    /// </summary>
    public IReadOnlyList<WatchedVideo> AddRange(IEnumerable<WatchedVideo> videos)
    {
        lock (_gate)
        {
            var added = new List<WatchedVideo>();
            foreach (var video in videos)
            {
                if (string.IsNullOrWhiteSpace(video.VideoId))
                {
                    continue;
                }

                if (_videos.TryAdd(video.VideoId, video))
                {
                    added.Add(video);
                }
            }

            return added;
        }
    }

    /// <summary>Snapshot of all tracked videos.</summary>
    public IReadOnlyList<WatchedVideo> Snapshot()
    {
        lock (_gate)
        {
            return _videos.Values.ToList();
        }
    }

    /// <summary>True once the video's pre-existing comments have been baselined.</summary>
    public bool IsBaselined(string videoId)
    {
        lock (_gate)
        {
            return _baselined.Contains(videoId);
        }
    }

    /// <summary>Marks the video as baselined after its comments were fetched successfully.</summary>
    public void MarkBaselined(string videoId)
    {
        lock (_gate)
        {
            _baselined.Add(videoId);
        }
    }

    /// <summary>Number of tracked videos.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _videos.Count;
            }
        }
    }
}
