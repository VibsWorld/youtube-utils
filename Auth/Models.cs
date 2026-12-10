using System.Text.Json.Serialization;

namespace YoutubeUtils.Auth;

/// <summary>
/// Shape of the Google OAuth credentials file. Mirrors Google's "installed"
/// (desktop) client_secret.json format, plus an optional cached "token" section
/// appended by this app.
/// </summary>
public sealed class GoogleOAuthCredentials
{
    [JsonPropertyName("installed")]
    public Installed? Installed { get; set; }

    [JsonPropertyName("token")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StoredToken? Token { get; set; }
}

public sealed class Installed
{
    [JsonPropertyName("client_id")]
    public string ClientId { get; set; } = "";

    [JsonPropertyName("project_id")]
    public string ProjectId { get; set; } = "";

    [JsonPropertyName("auth_uri")]
    public string AuthUri { get; set; } = "";

    [JsonPropertyName("token_uri")]
    public string TokenUri { get; set; } = "";

    [JsonPropertyName("auth_provider_x509_cert_url")]
    public string AuthProviderX509CertUrl { get; set; } = "";

    [JsonPropertyName("client_secret")]
    public string ClientSecret { get; set; } = "";

    [JsonPropertyName("redirect_uris")]
    public List<string> RedirectUris { get; set; } = new();
}

/// <summary>
/// Raw response from the OAuth token endpoint (https://oauth2.googleapis.com/token).
/// </summary>
public sealed class TokenResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = "";

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("scope")]
    public string? Scope { get; set; }

    [JsonPropertyName("token_type")]
    public string TokenType { get; set; } = "Bearer";
}

/// <summary>
/// The cached token, persisted inside the credentials file's "token" section.
/// </summary>
public sealed class StoredToken
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = "";

    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; } = "";

    [JsonPropertyName("scope")]
    public string Scope { get; set; } = "";

    [JsonPropertyName("token_type")]
    public string TokenType { get; set; } = "Bearer";

    [JsonPropertyName("expires_at_utc")]
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
