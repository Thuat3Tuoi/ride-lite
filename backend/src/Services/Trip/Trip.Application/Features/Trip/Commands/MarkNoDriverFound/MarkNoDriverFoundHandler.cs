using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.MarkNoDriverFound;

public sealed class MarkNoDriverFoundHandler : ICommandHandler<MarkNoDriverFoundCommand, MarkNoDriverFoundResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public MarkNoDriverFoundHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<MarkNoDriverFoundResult> HandleAsync(
        MarkNoDriverFoundCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.MarkNoDriverFound();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new MarkNoDriverFoundResult(
            trip.Id,
            trip.Status.ToString(),
            trip.UpdatedAt
        );
    }
}
