namespace RideLite.Security.ServiceTokens;

internal interface IServiceAccessTokenClient
{
    Task<ServiceAccessToken> RequestTokenAsync(CancellationToken cancellationToken);
}

internal sealed record ServiceAccessToken(string Value, int ExpiresInSeconds);
