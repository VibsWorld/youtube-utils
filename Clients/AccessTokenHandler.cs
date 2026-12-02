using System.Net.Http.Headers;
using YoutubeUtils.Auth;

namespace YoutubeUtils.Clients;

/// <summary>
/// Delegating handler that attaches the current OAuth bearer token to every
/// outgoing request on the YouTube Data API client.
/// </summary>
public sealed class AccessTokenHandler : DelegatingHandler
{
    private readonly ITokenProvider _tokenProvider;

    public AccessTokenHandler(ITokenProvider tokenProvider)
    {
        _tokenProvider = tokenProvider;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
