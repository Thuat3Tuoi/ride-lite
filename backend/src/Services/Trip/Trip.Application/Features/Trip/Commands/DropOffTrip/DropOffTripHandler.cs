using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed class DropOffTripHandler : ICommandHandler<DropOffTripCommand, DropOffTripResult>
{
    private readonly ITripRepository _tripRepository;

    public DropOffTripHandler(ITripRepository tripRepository)
    {
        _tripRepository = tripRepository;
    }

    public async Task<DropOffTripResult> HandleAsync(
        DropOffTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripRepository.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.DropOff();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripRepository.SaveChangesAsync(cancellationToken);

        return new DropOffTripResult(
            trip.Id,
            trip.Status.ToString(),
            trip.DroppedOffAt!.Value,
            trip.UpdatedAt
        );
    }
}

