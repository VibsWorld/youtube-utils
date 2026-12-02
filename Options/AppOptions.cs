namespace YoutubeUtils.Options;

/// <summary>
/// Runtime options for the console app, resolved from command-line arguments.
/// </summary>
public sealed class AppOptions
{
    /// <summary>The video used when the user provides no input on launch.</summary>
    public const string DefaultVideo = "fY1cXdAry60";

    /// <summary>YouTube video id, or a watch/shorts URL. Defaults to the sample video.</summary>
    public string Video { get; set; } = DefaultVideo;

    /// <summary>True when the video was supplied on the command line (suppresses the launch prompt).</summary>
    public bool VideoProvided { get; set; }

    /// <summary>YouTube channel id/handle to watch for new uploads (watch mode).</summary>
    public string ChannelId { get; set; } = "";

    /// <summary>True when a channel was supplied on the command line (enables channel watch).</summary>
    public bool ChannelProvided { get; set; }

    /// <summary>Path to the Google OAuth client credentials JSON file.</summary>
    public string CredentialsPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".claude",
        ".credentials.google.json");

    /// <summary>OAuth scope requested from Google.</summary>
    public string Scope { get; set; } = "https://www.googleapis.com/auth/youtube.force-ssl";

    /// <summary>Number of results per page (YouTube max is 100).</summary>
    public int MaxResults { get; set; } = 100;

    /// <summary>Maximum comment threads to fetch. 0 means fetch every page.</summary>
    public int Limit { get; set; } = 0;

    /// <summary>Optional path to write the full JSON snapshot of the comment threads.</summary>
    public string? Output { get; set; }

    /// <summary>When true, run the background watcher instead of a one-shot listing. Defaults to true.</summary>
    public bool Watch { get; set; } = true;

    public static AppOptions Parse(string[] args)
    {
        var options = new AppOptions();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            string Next() =>
                i + 1 < args.Length
                    ? args[++i]
                    : throw new ArgumentException($"Missing value for '{arg}'.");

            switch (arg)
            {
                case "--video" or "-v":
                    options.Video = Next();
                    options.VideoProvided = true;
                    break;
                case "--channel":
                    options.ChannelId = Next();
                    options.ChannelProvided = true;
                    break;
                case "--credentials":
                    options.CredentialsPath = Next();
                    break;
                case "--output" or "-o":
                    options.Output = Next();
                    break;
                case "--limit":
                    options.Limit = int.Parse(Next());
                    break;
                case "--max-results":
                    options.MaxResults = int.Parse(Next());
                    break;
                case "--watch" or "-w":
                    options.Watch = true;
                    break;
                case "--once":
                    options.Watch = false;
                    break;
                case "--help" or "-h":
                    PrintUsage();
                    Environment.Exit(0);
                    break;
                default:
                    // A bare argument (not a flag) is treated as the video id/URL.
                    if (!arg.StartsWith('-'))
                    {
                        options.Video = arg;
                        options.VideoProvided = true;
                    }
                    break;
            }
        }

        return options;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            YouTube Data API v3 — comment lister + channel upload watcher

            Usage:
              youtube_utils [options]

            Options:
              --video, -v <id|url>      Video id or watch/shorts URL (prompted if omitted)
              --channel <id|handle>     Channel id (UC…) or @handle to watch for new uploads
              --credentials <path>      Google OAuth client credentials JSON (default: ~/.claude/.credentials.google.json)
              --output, -o <path>       Write the full comment-thread JSON snapshot to this file
              --limit <n>               Stop after n comment threads (0 = all pages)
              --max-results <n>         Results per page, 1..100 (default: 100)
              --watch, -w               Poll for new comments and email on change (default)
              --once                    List all comments once, then exit
              --help, -h                Show this help
            """);
    }
}
