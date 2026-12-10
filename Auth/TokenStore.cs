using System.Text.Json;
using YoutubeUtils.Options;

namespace YoutubeUtils.Auth;

/// <summary>
/// Persists the OAuth token cache inside the Google credentials file, under a
/// top-level "token" section, so credentials and token live in one place.
/// The existing "installed" section is always preserved on write.
/// </summary>
public sealed class TokenStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _credentialsPath;
    private readonly GoogleOAuthCredentials _credentials;

    public TokenStore(AppOptions options, GoogleOAuthCredentials credentials)
    {
        _credentialsPath = options.CredentialsPath;
        _credentials = credentials;
    }

    public string Path => _credentialsPath;

    public StoredToken? Load() => _credentials.Token;

    public void Save(StoredToken token)
    {
        _credentials.Token = token;
        File.WriteAllText(_credentialsPath, JsonSerializer.Serialize(_credentials, JsonOptions));
    }

    /// <summary>
    /// Drops the cached token from the credentials file. Called when the refresh
    /// token has expired or been revoked, so a stale token is never reused.
    /// </summary>
    public void Clear()
    {
        _credentials.Token = null;
        File.WriteAllText(_credentialsPath, JsonSerializer.Serialize(_credentials, JsonOptions));
    }
}
