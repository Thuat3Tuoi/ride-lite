using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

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

        var sameConfirmedPayment = trip.PaymentId == command.PaymentId && trip.PaidAt is not null;
        if (trip.Status != TripStatus.COMPLETED || !sameConfirmedPayment)
        {
            try
            {
                if (trip.Status == TripStatus.PAID && sameConfirmedPayment)
                {
                    trip.CompleteTrip();
                }
                else
                {
                    trip.MarkPaymentSuccessful(command.PaymentId);
                }

                trip.CheckoutRetry?.RecordCheckout(command.PaymentId, awaitingPayment: false);
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            await _tripRepository.SaveChangesAsync(cancellationToken);
        }

        return new MarkTripPaidResult(
            trip.Id,
            trip.Status.ToString(),
            trip.PaymentId!.Value,
            trip.PaidAt!.Value,
            trip.UpdatedAt
        );
    }
}

