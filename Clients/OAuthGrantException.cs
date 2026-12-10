namespace YoutubeUtils.Clients;

/// <summary>
/// Raised when Google rejects a grant (HTTP 400 <c>invalid_grant</c>) — the refresh
/// token has expired or been revoked. The cached token must be discarded and the
/// user must consent again; retrying the same token can never succeed.
/// </summary>
public sealed class OAuthGrantException : Exception
{
    public OAuthGrantException(string message)
        : base(message)
    {
    }
}
