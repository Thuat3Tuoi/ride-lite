using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.Trip.Queries.GetTripById;

namespace Trip.Application.Features.Trip.Queries.GetTripsByRiderId;

public sealed class GetTripsByRiderIdHandler : IQueryHandler<GetTripsByRiderIdQuery, GetTripsByRiderIdResult>
{
    private readonly ITripReader _tripReader;

    public GetTripsByRiderIdHandler(ITripReader tripReader)
    {
        _tripReader = tripReader;
    }

    public async Task<GetTripsByRiderIdResult> HandleAsync(
        GetTripsByRiderIdQuery query,
        CancellationToken cancellationToken = default)
    {
        var trips = await _tripReader.GetByRiderIdAsync(query.RiderId, cancellationToken);

        var items = trips.Select(t => new GetTripByIdResult(
            t.Id,
            t.DriverId,
            t.RiderId,
            t.PickupAddress,
            t.PickupLatitude,
            t.PickupLongitude,
            t.DropoffAddress,
            t.DropoffLatitude,
            t.DropoffLongitude,
            t.Cost,
            t.Status.ToString(),
            t.CreatedAt,
            t.UpdatedAt,
            t.AcceptedAt,
            t.DriverArrivedAt,
            t.StartedAt,
            t.CompletedAt,
            t.CancelledAt,
            t.CancelledBy?.ToString(),
            t.CancelReason,
            t.PaymentId,
            t.PricingMethod
        )).ToList();

        return new GetTripsByRiderIdResult(items);
    }
}
