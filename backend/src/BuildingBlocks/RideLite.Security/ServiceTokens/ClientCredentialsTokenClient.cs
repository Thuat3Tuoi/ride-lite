using System.Net.Http.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

using RideLite.Security.Authentication;

namespace RideLite.Security.ServiceTokens;

internal sealed class ClientCredentialsTokenClient(
    IHttpClientFactory clients, IConfiguration configuration, IHostEnvironment environment) : IServiceAccessTokenClient
{
    internal const string HttpClientName = nameof(ClientCredentialsTokenClient);

    public async Task<ServiceAccessToken> RequestTokenAsync(CancellationToken cancellationToken)
    {
        var settings = configuration.GetSection("ServiceIdentity");
        var endpoint = settings["TokenEndpoint"];
        var clientId = settings["ClientId"];
        var secret = settings["ClientSecret"];
        var allowHttp = OidcTransport.AllowsHttp(configuration, environment);

        if (!OidcTransport.IsAllowedUrl(endpoint, allowHttp)
            || string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(secret))
        {
            throw new HttpRequestException("ServiceIdentity is missing a token endpoint or client credentials.");
        }

        using var client = clients.CreateClient(HttpClientName);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = secret
        });
        using var response = await client.PostAsync(endpoint, form, cancellationToken);
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
        {
            throw new HttpRequestException("The identity provider did not return a service access token.");
        }

        return new ServiceAccessToken(token.AccessToken, token.ExpiresIn);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
