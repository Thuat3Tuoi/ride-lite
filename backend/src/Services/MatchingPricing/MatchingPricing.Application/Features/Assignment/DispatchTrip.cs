namespace MatchingPricing.Application.Features.Assignment;

public sealed record DispatchTrip(
    string Status,
    long? DriverId,
    decimal PickupLatitude,
    decimal PickupLongitude)
{
    public long RiderId { get; init; }

    public bool IsSearching => Status == "SEARCHING_DRIVER";

    public bool HasAccepted(long driverId) => Status == "DRIVER_ACCEPTED" && DriverId == driverId;
}
