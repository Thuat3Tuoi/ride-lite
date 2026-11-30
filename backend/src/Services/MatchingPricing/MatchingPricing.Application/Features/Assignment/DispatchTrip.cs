namespace MatchingPricing.Application.Features.Assignment;

public sealed record DispatchTrip(
    string Status,
    long? DriverId,
    decimal PickupLatitude,
    decimal PickupLongitude)
{
    public bool IsSearching => Status == "SEARCHING_DRIVER";
}
