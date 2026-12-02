using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.DriverArrive;

public sealed class DriverArriveHandler : ICommandHandler<DriverArriveCommand, DriverArriveResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public DriverArriveHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<DriverArriveResult> HandleAsync(
        DriverArriveCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.DriverArrive();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new DriverArriveResult(
            trip.Id,
            trip.Status.ToString(),
            trip.DriverArrivedAt!.Value,
            trip.UpdatedAt
        );
    }
}
