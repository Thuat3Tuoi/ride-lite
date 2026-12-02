namespace RideLite.Security.ServiceTokens;

internal sealed class CachedServiceAccessTokenProvider(
    IServiceAccessTokenClient client, TimeProvider clock) : IServiceAccessTokenProvider, IDisposable
{
    private const int RefreshBufferSeconds = 15;

    private readonly SemaphoreSlim _gate = new(1);
    private CachedToken? _token;

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is { } cached && cached.RefreshAt > clock.GetUtcNow())
            {
                return cached.Value;
            }

            var token = await client.RequestTokenAsync(cancellationToken);
            var refreshInSeconds = Math.Max(0, token.ExpiresInSeconds - RefreshBufferSeconds);
            _token = new CachedToken(token.Value, clock.GetUtcNow().AddSeconds(refreshInSeconds));
            return token.Value;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private sealed record CachedToken(string Value, DateTimeOffset RefreshAt);
}
