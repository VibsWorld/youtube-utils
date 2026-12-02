using System.Diagnostics;
using YoutubeUtils.Clients;
using YoutubeUtils.Options;

namespace YoutubeUtils.Auth;

/// <summary>
/// Drives the OAuth 2.0 authorization-code flow for an installed (desktop) app:
/// opens the browser, captures the loopback redirect, and exchanges the code for tokens.
/// </summary>
public sealed class GoogleOAuthService
{
    private readonly OAuthClient _oauth;
    private readonly AppOptions _options;

    public GoogleOAuthService(OAuthClient oauth, AppOptions options)
    {
        _oauth = oauth;
        _options = options;
    }

    public async Task<StoredToken> AuthorizeAsync(GoogleOAuthCredentials credentials, CancellationToken ct)
    {
        using var listener = LoopbackRedirectListener.Start();

        var authorizationUrl = BuildAuthorizationUrl(credentials, listener.RedirectUri, _options.Scope);

        Console.WriteLine();
        Console.WriteLine("A browser window will open so you can sign in to Google and grant access.");
        Console.WriteLine("If it does not open automatically, paste this URL into your browser:");
        Console.WriteLine(authorizationUrl);
        Console.WriteLine();

        OpenBrowser(authorizationUrl);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));

        var code = await listener.WaitForCodeAsync(timeout.Token);
        var response = await _oauth.ExchangeCodeAsync(credentials, code, listener.RedirectUri, ct);

        if (string.IsNullOrEmpty(response.RefreshToken))
        {
            throw new InvalidOperationException(
                "Google did not return a refresh token. Delete the cached token file and re-run with fresh consent.");
        }

        return new StoredToken
        {
            AccessToken = response.AccessToken,
            RefreshToken = response.RefreshToken,
            Scope = response.Scope ?? _options.Scope,
            TokenType = response.TokenType,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(response.ExpiresIn),
        };
    }

    private static string BuildAuthorizationUrl(GoogleOAuthCredentials credentials, string redirectUri, string scope)
    {
        var clientId = credentials.Installed?.ClientId
            ?? throw new InvalidOperationException("The OAuth credentials are missing a client id.");

        var query = new Dictionary<string, string?>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scope,
            ["access_type"] = "offline",
            ["include_granted_scopes"] = "true",
            ["prompt"] = "consent",
        };

        var queryString = string.Join("&", query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value ?? "")}"));
        return "https://accounts.google.com/o/oauth2/auth?" + queryString;
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not open the browser automatically: {ex.Message}");
        }
    }
}
