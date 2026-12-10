using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YoutubeUtils;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Options;
using YoutubeUtils.Services;

var options = AppOptions.Parse(args);

var credentials = LoadCredentials(options.CredentialsPath);

// Startup sign-in choice: let the user deliberately relaunch the Google consent
// dialog instead of only falling back to it after the cached token has failed.
if (options.Reauthorize || PromptForReauthorization(credentials))
{
    // Dropping the cached token makes TokenService start the browser consent
    // flow on the first request (it loads the token from this same instance).
    credentials.Token = null;
    Console.WriteLine("Discarding the cached Google token — the browser consent dialog opens on the first request.");
}

var builder = Host.CreateApplicationBuilder(args);

// Channel-watch settings must be known before the video prompt: with channel watch
// enabled and no --video, the user is prompted for a video but can press Enter to
// run channel-only (watch new uploads and their comments, without a seed video).
var channelWatch =
    builder.Configuration.GetSection("ChannelWatch").Get<ChannelWatchOptions>() ?? new ChannelWatchOptions();
if (options.ChannelProvided)
{
    channelWatch.Enabled = true;
    channelWatch.ChannelId = options.ChannelId;
}

if (options.Videos.Count == 0)
{
    var input = PromptForVideo(options.Watch && channelWatch.Enabled);
    if (!string.IsNullOrWhiteSpace(input))
    {
        options.Videos.Add(input);
    }
}

// Seed the comment watcher with the video(s) supplied on the command line / prompt.
var watchedVideos = new WatchedVideoRegistry();
foreach (var value in options.Videos)
{
    watchedVideos.AddRange(new[] { new WatchedVideo { VideoId = VideoIdParser.Resolve(value) } });
}

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(credentials);

// Typed client for the Google OAuth token endpoint.
builder.Services.AddHttpClient<OAuthClient>(c => c.BaseAddress = new Uri("https://oauth2.googleapis.com/"));

builder.Services.AddSingleton<TokenStore>();
builder.Services.AddSingleton<GoogleOAuthService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<ITokenProvider>(sp => sp.GetRequiredService<TokenService>());

// Typed client for the YouTube Data API v3, with a bearer-token handler on the pipeline.
builder.Services.AddTransient<AccessTokenHandler>();
builder.Services.AddHttpClient<YouTubeDataClient>(c =>
{
    c.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/");
    c.Timeout = TimeSpan.FromSeconds(60);
}).AddHttpMessageHandler<AccessTokenHandler>();

// Watcher configuration, bound from appsettings.json.
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Polling").Get<PollingOptions>() ?? new PollingOptions());
builder.Services.AddSingleton(
    builder.Configuration.GetSection("EmailSettings").Get<EmailSettings>() ?? new EmailSettings());
builder.Services.AddSingleton(
    builder.Configuration.GetSection("Notifications").Get<NotificationOptions>() ?? new NotificationOptions());
builder.Services.AddSingleton(channelWatch);
builder.Services.AddSingleton(watchedVideos);

builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

builder.Services.AddSingleton<App>();

if (options.Watch)
{
    builder.Services.AddHostedService<CommentPollingService>();

    if (channelWatch.Enabled)
    {
        if (string.IsNullOrWhiteSpace(channelWatch.ChannelId))
        {
            channelWatch.ChannelId = PromptForChannel();
        }

        if (!string.IsNullOrWhiteSpace(channelWatch.ChannelId))
        {
            builder.Services.AddHostedService<ChannelPollingService>();
        }
        else
        {
            Console.WriteLine("Channel watch is enabled but no channel id was provided — skipping channel notifications.");
        }
    }
}

using var host = builder.Build();

if (options.Watch)
{
    await host.RunAsync();
}
else
{
    await host.Services.GetRequiredService<App>().RunAsync();
}

static string PromptForVideo(bool channelOnly)
{
    var fallbackHint = channelOnly ? "press Enter to watch the channel only" : "press Enter to use the sample video";
    Console.WriteLine($"Paste a YouTube video URL or id ({fallbackHint}):");
    Console.Write("> ");

    var input = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(input))
    {
        if (channelOnly)
        {
            Console.WriteLine("No video id provided — watching the channel only (new uploads and their comments).");
            return string.Empty;
        }

        Console.WriteLine($"Using default video: {AppOptions.DefaultVideo}");
        return AppOptions.DefaultVideo;
    }

    return input;
}

static bool PromptForReauthorization(GoogleOAuthCredentials credentials)
{
    // No cached token means the consent flow runs anyway, and a non-interactive
    // run (redirected stdin, e.g. a scheduled task) must never block here.
    if (credentials.Token is null || Console.IsInputRedirected)
    {
        return false;
    }

    Console.WriteLine();
    Console.WriteLine("Google sign-in: a cached token is available.");
    Console.WriteLine("  [Enter] continue with the cached token");
    Console.WriteLine("  [auth]  re-run the Google consent dialog in the browser");
    Console.Write("> ");

    var input = Console.ReadLine()?.Trim();
    return string.Equals(input, "auth", StringComparison.OrdinalIgnoreCase);
}

static string PromptForChannel()
{
    Console.WriteLine("Paste a YouTube channel id or @handle to watch for new uploads:");
    Console.Write("> ");
    return Console.ReadLine()?.Trim() ?? string.Empty;
}

static GoogleOAuthCredentials LoadCredentials(string path)
{
    if (!File.Exists(path))
    {
        throw new FileNotFoundException($"Google credentials file not found: {path}", path);
    }

    var credentials = JsonSerializer.Deserialize<GoogleOAuthCredentials>(File.ReadAllText(path))
        ?? throw new InvalidOperationException("Failed to parse the Google credentials file.");

    var installed = credentials.Installed;
    if (installed is null
        || string.IsNullOrEmpty(installed.ClientId)
        || string.IsNullOrEmpty(installed.ClientSecret))
    {
        throw new InvalidOperationException(
            "The credentials file must contain an 'installed' OAuth client with client_id and client_secret.");
    }

    return credentials;
}
