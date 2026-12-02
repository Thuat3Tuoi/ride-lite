using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using RideLite.Security.ServiceTokens;

namespace Trip.Integration.Tests.Infrastructure;

public sealed class ServiceAccessTokenTests
{
    [Fact]
    public async Task RegisteredHandler_AcquiresAndRefreshesTokenAcrossRequests()
    {
        var clock = new TestClock();
        using var tokenEndpoint = new TokenEndpoint();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["ServiceIdentity:TokenEndpoint"] = "https://identity.example.test/token";
        builder.Configuration["ServiceIdentity:ClientId"] = "trip-service";
        builder.Configuration["ServiceIdentity:ClientSecret"] = "test-client-secret";
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddServiceAccessTokens();
        builder.Services.AddSingleton<IHttpClientFactory>(new TokenHttpClientFactory(tokenEndpoint));

        await using var app = builder.Build();
        using var handler = app.Services.GetRequiredService<ServiceAccessTokenHandler>();
        handler.InnerHandler = new EchoAuthorization();
        using var client = new HttpClient(handler, disposeHandler: false);

        var firstRequests = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => client.GetStringAsync("https://payment.example.test/payments")));

        Assert.All(firstRequests, header => Assert.Equal("Bearer token-1", header));
        Assert.Equal(1, tokenEndpoint.RequestCount);

        clock.Advance(TimeSpan.FromSeconds(44));
        Assert.Equal("Bearer token-1", await client.GetStringAsync("https://payment.example.test/payments"));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Bearer token-2", await client.GetStringAsync("https://payment.example.test/payments"));
        Assert.Equal(2, tokenEndpoint.RequestCount);
    }

    [Fact]
    public async Task Handler_UsesSubstitutedTokenProvider()
    {
        using var handler = new ServiceAccessTokenHandler(new FixedTokenProvider())
        {
            InnerHandler = new EchoAuthorization()
        };
        using var client = new HttpClient(handler, disposeHandler: false);

        Assert.Equal("Bearer replacement", await client.GetStringAsync("https://payment.example.test/payments"));
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _utcNow = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan elapsed) => _utcNow += elapsed;
    }

    private sealed class TokenHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        private int _requestCount;

        public int RequestCount => _requestCount;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var number = Interlocked.Increment(ref _requestCount);

            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://identity.example.test/token", request.RequestUri?.AbsoluteUri);
            Assert.Equal("grant_type=client_credentials&client_id=trip-service&client_secret=test-client-secret",
                await request.Content!.ReadAsStringAsync(cancellationToken));
            await Task.Yield();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { access_token = $"token-{number}", expires_in = 60 })
            };
        }
    }

    private sealed class EchoAuthorization : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.Headers.Authorization!.ToString())
            });
        }
    }

    private sealed class FixedTokenProvider : IServiceAccessTokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken cancellationToken) => Task.FromResult("replacement");
    }
}
