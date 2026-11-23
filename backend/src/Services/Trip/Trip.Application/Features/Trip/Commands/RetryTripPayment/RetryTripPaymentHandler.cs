using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed class RetryTripPaymentHandler : ICommandHandler<RetryTripPaymentCommand, RetryTripPaymentResult>
{
    private readonly ITripRepository _tripRepository;

    public RetryTripPaymentHandler(ITripRepository tripRepository)
    {
        _tripRepository = tripRepository;
    }

    public async Task<RetryTripPaymentResult> HandleAsync(
        RetryTripPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripRepository.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.RetryPayment();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripRepository.SaveChangesAsync(cancellationToken);

        return new RetryTripPaymentResult(
            trip.Id,
            trip.Status.ToString(),
            trip.UpdatedAt
        );
    }
}

