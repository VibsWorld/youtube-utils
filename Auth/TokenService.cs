using YoutubeUtils.Clients;

namespace YoutubeUtils.Auth;

/// <summary>
/// Caches the OAuth token in memory and refreshes it when it is close to expiry.
/// On first use (or when no refresh token is available) it triggers the browser flow.
/// </summary>
public sealed class TokenService : ITokenProvider
{
    private readonly GoogleOAuthService _auth;
    private readonly OAuthClient _oauth;
    private readonly TokenStore _store;
    private readonly GoogleOAuthCredentials _credentials;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private StoredToken? _token;

    public TokenService(
        GoogleOAuthService auth,
        OAuthClient oauth,
        TokenStore store,
        GoogleOAuthCredentials credentials)
    {
        _auth = auth;
        _oauth = oauth;
        _store = store;
        _credentials = credentials;
        _token = store.Load();
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is null)
            {
                Console.WriteLine("No cached token found — starting the authorization flow.");
                _token = await _auth.AuthorizeAsync(_credentials, ct);
                _store.Save(_token);
                return _token.AccessToken;
            }

            // Refresh a little early to avoid using a token that expires mid-flight.
            if (_token.ExpiresAtUtc <= DateTimeOffset.UtcNow.AddSeconds(30))
            {
                _token = await RefreshAsync(_token, ct);
                _store.Save(_token);
            }

            return _token.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<StoredToken> RefreshAsync(StoredToken current, CancellationToken ct)
    {
        var response = await _oauth.RefreshAsync(_credentials, current.RefreshToken, ct);
        return new StoredToken
        {
            AccessToken = response.AccessToken,
            RefreshToken = response.RefreshToken ?? current.RefreshToken,
            Scope = response.Scope ?? current.Scope,
            TokenType = response.TokenType,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(response.ExpiresIn),
        };
    }
}
