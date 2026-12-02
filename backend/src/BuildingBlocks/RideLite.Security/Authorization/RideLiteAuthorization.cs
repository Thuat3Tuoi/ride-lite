using Microsoft.Extensions.DependencyInjection;

namespace RideLite.Security.Authorization;

public static class RideLiteAuthorization
{
    public const string UserPolicy = "RideLiteUser";
    public const string OperatorPolicy = "RideLiteOperator";

    public static IServiceCollection AddRideLiteAuthorization(this IServiceCollection services)
    {
        return services.AddAuthorization(options =>
        {
            options.AddPolicy(UserPolicy, policy =>
                policy.RequireAuthenticatedUser().RequireRole(RideLiteAccess.UserRoles));
                
            options.AddPolicy(OperatorPolicy, policy =>
                policy.RequireAuthenticatedUser().RequireRole(RideLiteAccess.Operator));
        });
    }
}
