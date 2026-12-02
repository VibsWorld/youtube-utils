namespace YoutubeUtils.Auth;

/// <summary>
/// Supplies a current, non-expired access token, authorizing/refreshing as needed.
/// </summary>
public interface ITokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken ct = default);
}
