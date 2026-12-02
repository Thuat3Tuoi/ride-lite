using System.Text.Json;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using RideLite.Security.Authorization;

namespace RideLite.Security.Authentication;

internal sealed class RideLiteJwtBearerEvents(string? issuer) : JwtBearerEvents
{
    public override Task TokenValidated(TokenValidatedContext context)
    {
        if (issuer is null || context.SecurityToken is not JsonWebToken token || token.Issuer != issuer
            || !HasSubject(token))
        {
            context.Fail("The access token must contain a subject from the configured issuer.");
            return Task.CompletedTask;
        }

        var principal = context.Principal!;
        var serviceRoles = RideLiteAccess.ServiceRoles.Where(principal.IsInRole).ToArray();
        if (serviceRoles.Length > 0)
        {
            var clientId = principal.FindFirst("azp")?.Value ?? principal.FindFirst("client_id")?.Value;
            if (serviceRoles is not [var role] || role != clientId || RideLiteAccess.UserRoles.Any(principal.IsInRole))
            {
                context.Fail("The service identity does not match its client role.");
            }
        }

        return Task.CompletedTask;
    }

    private static bool HasSubject(JsonWebToken token)
    {
        using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(token.EncodedPayload));
        
        return payload.RootElement.TryGetProperty(JwtRegisteredClaimNames.Sub, out var subject)
            && subject.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(subject.GetString());
    }
}
