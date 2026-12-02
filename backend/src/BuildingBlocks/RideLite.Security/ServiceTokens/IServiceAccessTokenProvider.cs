namespace RideLite.Security.ServiceTokens;

public interface IServiceAccessTokenProvider
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
}
