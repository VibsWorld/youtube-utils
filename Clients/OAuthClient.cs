using System.Net.Http.Json;
using YoutubeUtils.Auth;

namespace YoutubeUtils.Clients;

/// <summary>
/// Typed <see cref="HttpClient"/> for the Google OAuth token endpoint.
/// </summary>
public sealed class OAuthClient
{
    private readonly HttpClient _http;

    public OAuthClient(HttpClient http) => _http = http;

    public async Task<TokenResponse> ExchangeCodeAsync(
        GoogleOAuthCredentials credentials,
        string code,
        string redirectUri,
        CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = credentials.Installed!.ClientId,
            ["client_secret"] = credentials.Installed.ClientSecret,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
        };

        using var response = await _http.PostAsync("token", new FormUrlEncodedContent(form), ct);
        return await ReadTokenAsync(response, ct);
    }

    public async Task<TokenResponse> RefreshAsync(
        GoogleOAuthCredentials credentials,
        string refreshToken,
        CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["refresh_token"] = refreshToken,
            ["client_id"] = credentials.Installed!.ClientId,
            ["client_secret"] = credentials.Installed.ClientSecret,
            ["grant_type"] = "refresh_token",
        };

        using var response = await _http.PostAsync("token", new FormUrlEncodedContent(form), ct);
        return await ReadTokenAsync(response, ct);
    }

    private static async Task<TokenResponse> ReadTokenAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var message = $"Token endpoint returned {(int)response.StatusCode} {response.ReasonPhrase}: {body}";

            // invalid_grant means the refresh token itself is dead (expired or
            // revoked) — a retry is pointless, the user must consent again.
            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest
                && body.Contains("\"invalid_grant\"", StringComparison.Ordinal))
            {
                throw new OAuthGrantException(message);
            }

            throw new InvalidOperationException(message);
        }

        return await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Token endpoint returned an empty response.");
    }
}
