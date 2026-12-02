using System.Globalization;
using System.Security.Claims;

namespace RideLite.Security.Authorization;

public static class RideLiteAccess
{
    public const string Rider = "rider";
    public const string Driver = "driver";
    public const string Operator = "operator";
    public const string TripService = "trip-service";
    public const string MatchingService = "matching-pricing-service";
    public const string PaymentService = "payment-service";

    public const string Users = Rider + "," + Driver + "," + Operator;
    public const string Drivers = Driver + "," + Operator;
    public const string Riders = Rider + "," + Operator;

    public static IReadOnlyList<string> UserRoles { get; } = [Rider, Driver, Operator];
    public static IReadOnlyList<string> ServiceRoles { get; } = [TripService, MatchingService, PaymentService];

    public static bool IsOperator(this ClaimsPrincipal principal) => principal.IsInRole(Operator);

    public static long? RiderId(this ClaimsPrincipal principal) => ResourceId(principal, Rider, "rider_id");

    public static long? DriverId(this ClaimsPrincipal principal) => ResourceId(principal, Driver, "driver_id");

    public static bool OwnsTrip(this ClaimsPrincipal principal, long riderId, long? driverId) =>
        principal.RiderId() == riderId || (driverId is long assignedDriver && principal.DriverId() == assignedDriver);

    private static long? ResourceId(ClaimsPrincipal principal, string role, string claimType)
    {
        var claims = principal.FindAll(claimType).ToArray();

        return principal.IsInRole(role)
            && claims is [var claim]
            && long.TryParse(claim.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0
            ? id
            : null;
    }
}
