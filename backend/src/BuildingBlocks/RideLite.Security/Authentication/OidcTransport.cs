using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace RideLite.Security.Authentication;

internal static class OidcTransport
{
    internal static bool AllowsHttp(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() && configuration.GetValue<bool>("Jwt:AllowHttpMetadata");

    internal static bool IsAllowedUrl(string? value, bool allowHttp) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps || (allowHttp && url.Scheme == Uri.UriSchemeHttp));
}
