using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YoutubeUtils;
using YoutubeUtils.Auth;
using YoutubeUtils.Clients;
using YoutubeUtils.Options;

var options = AppOptions.Parse(args);

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(LoadCredentials(options.CredentialsPath));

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

builder.Services.AddSingleton<App>();

using var host = builder.Build();
await host.Services.GetRequiredService<App>().RunAsync();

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
