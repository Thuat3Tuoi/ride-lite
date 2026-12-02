using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace RideLite.Security.Authentication;

public static class RideLiteAuthentication
{
    public static void AddRideLiteAuthentication(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection("Jwt");
        var issuer = settings["Authority"];
        var audience = settings["Audience"];
        var metadata = settings["MetadataAddress"];
        var allowHttp = OidcTransport.AllowsHttp(builder.Configuration, builder.Environment);
        var configured = !string.IsNullOrWhiteSpace(issuer);

        if (configured && (!OidcTransport.IsAllowedUrl(issuer, allowHttp) || string.IsNullOrWhiteSpace(audience)
                           || (!string.IsNullOrWhiteSpace(metadata) && !OidcTransport.IsAllowedUrl(metadata, allowHttp))))
        {
            throw new InvalidOperationException("Configure Jwt:Authority and Jwt:Audience. OIDC URLs must use HTTPS outside local development.");
        }

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = configured ? issuer : null;
                options.MetadataAddress = configured ? metadata ?? string.Empty : string.Empty;
                options.RequireHttpsMetadata = !allowHttp;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = "role",
                    ValidIssuer = configured ? issuer : null,
                    ValidAudience = configured ? audience : null,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new RideLiteJwtBearerEvents(configured ? issuer : null);
            });
    }
}
