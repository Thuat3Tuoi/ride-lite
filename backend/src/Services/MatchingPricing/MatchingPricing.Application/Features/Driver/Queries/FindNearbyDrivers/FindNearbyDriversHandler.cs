using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Application.Features.Driver.Queries.GetDriverById;
using MatchingPricing.Domain.Geography;

namespace MatchingPricing.Application.Features.Driver.Queries.FindNearbyDrivers;

public sealed class FindNearbyDriversHandler : IQueryHandler<FindNearbyDriversQuery, FindNearbyDriversResult>
{
    private readonly IDriverRepository _driverRepository;

    public FindNearbyDriversHandler(IDriverRepository driverRepository)
    {
        _driverRepository = driverRepository;
    }

    public async Task<FindNearbyDriversResult> HandleAsync(
        FindNearbyDriversQuery query,
        CancellationToken cancellationToken = default)
    {
        var radius = query.RadiusKm <= 0 ? 10.0 : query.RadiusKm;
        var limit = query.Limit is < 1 or > 50 ? 10 : query.Limit;

        var availableDrivers = await _driverRepository.GetAvailableNearbyDriversAsync(
            query.PickupLatitude,
            query.PickupLongitude,
            radius,
            limit,
            cancellationToken: cancellationToken
        );

        var items = availableDrivers.Select(d =>
        {
            var dist = d.Latitude.HasValue && d.Longitude.HasValue
                ? GeoDistance.KilometersBetween(query.PickupLatitude, query.PickupLongitude, d.Latitude.Value, d.Longitude.Value)
                : 0.0;

            var dto = new GetDriverByIdResult(
                d.Id,
                d.FullName,
                d.PhoneNumber,
                d.DateOfBirth,
                d.Latitude,
                d.Longitude,
                d.Location,
                d.Status.ToString(),
                d.LocationUpdatedAt,
                d.CreatedAt,
                d.UpdatedAt
            );

            return new NearbyDriverItem(dto, Math.Round(dist, 2));
        }).ToList();

        return new FindNearbyDriversResult(items);
    }
}

