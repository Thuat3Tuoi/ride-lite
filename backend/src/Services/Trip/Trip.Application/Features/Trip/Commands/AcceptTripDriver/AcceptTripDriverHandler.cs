using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.AcceptTripDriver;

public sealed class AcceptTripDriverHandler : ICommandHandler<AcceptTripDriverCommand, AcceptTripDriverResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public AcceptTripDriverHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<AcceptTripDriverResult> HandleAsync(
        AcceptTripDriverCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.AcceptDriver(command.DriverId);
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }
        catch (ArgumentException)
        {
            throw new AppException(TripErrors.InvalidDriverId);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new AcceptTripDriverResult(
            trip.Id,
            trip.DriverId!.Value,
            trip.Status.ToString(),
            trip.AcceptedAt!.Value,
            trip.UpdatedAt
        );
    }
}
