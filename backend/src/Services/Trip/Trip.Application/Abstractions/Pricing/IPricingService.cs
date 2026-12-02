namespace Trip.Application.Abstractions.Pricing;

public interface IPricingService
{
    Task<TripFare> CalculateFareAsync(
        decimal pickupLatitude,
        decimal pickupLongitude,
        decimal dropoffLatitude,
        decimal dropoffLongitude,
        CancellationToken cancellationToken = default
    );
}

