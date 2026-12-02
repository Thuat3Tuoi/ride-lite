using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.Trip.Commands.MarkTripPaid;

public sealed class MarkTripPaidHandler : ICommandHandler<MarkTripPaidCommand, MarkTripPaidResult>
{
    private readonly ITripRepository _tripRepository;

    public MarkTripPaidHandler(ITripRepository tripRepository)
    {
        _tripRepository = tripRepository;
    }

    public async Task<MarkTripPaidResult> HandleAsync(
        MarkTripPaidCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripRepository.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        if (!IsAlreadyConfirmed(trip, command.PaymentId))
        {
            try
            {
                trip.MarkPaymentSuccessful(command.PaymentId);
                trip.CheckoutRetry?.RecordCheckout(command.PaymentId, awaitingPayment: false);
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            try
            {
                await _tripRepository.SaveChangesAsync(cancellationToken);
            }
            catch (AppException exception) when (exception.Error == TripErrors.ConcurrentStatusChange)
            {
                await _tripRepository.ReloadAsync(trip, cancellationToken);
                if (!IsAlreadyConfirmed(trip, command.PaymentId))
                {
                    throw;
                }
            }
        }

        return new MarkTripPaidResult(
            trip.Id,
            trip.Status.ToString(),
            trip.PaymentId!.Value,
            trip.PaidAt!.Value,
            trip.UpdatedAt
        );
    }

    private static bool IsAlreadyConfirmed(TripEntity trip, long paymentId) =>
        trip.Status is TripStatus.PAID or TripStatus.COMPLETED
        && trip.PaymentId == paymentId && trip.PaidAt is not null;
}

