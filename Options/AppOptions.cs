namespace YoutubeUtils.Options;

/// <summary>
/// Runtime options for the console app, resolved from command-line arguments.
/// </summary>
public sealed class AppOptions
{
    /// <summary>YouTube video id, or a watch/shorts URL. Defaults to the sample video.</summary>
    public string Video { get; set; } = "fY1cXdAry60";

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
                case "--help" or "-h":
                    PrintUsage();
                    Environment.Exit(0);
                    break;
                default:
                    // A bare argument (not a flag) is treated as the video id/URL.
                    if (!arg.StartsWith('-'))
                    {
                        options.Video = arg;
                    }
                    break;
            }
        }

        return options;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            YouTube Data API v3 — comment lister

            Usage:
              youtube_utils [options]

            Options:
              --video, -v <id|url>      Video id or watch/shorts URL (default: fY1cXdAry60)
              --credentials <path>      Google OAuth client credentials JSON (default: ~/.claude/.credentials.google.json)
              --output, -o <path>       Write the full comment-thread JSON snapshot to this file
              --limit <n>               Stop after n comment threads (0 = all pages)
              --max-results <n>         Results per page, 1..100 (default: 100)
              --help, -h                Show this help
            """);
    }
}
