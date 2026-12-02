using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.StartTrip;

public sealed class StartTripHandler : ICommandHandler<StartTripCommand, StartTripResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public StartTripHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<StartTripResult> HandleAsync(
        StartTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.StartTrip();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new StartTripResult(
            trip.Id,
            trip.Status.ToString(),
            trip.StartedAt!.Value,
            trip.UpdatedAt
        );
    }
}
