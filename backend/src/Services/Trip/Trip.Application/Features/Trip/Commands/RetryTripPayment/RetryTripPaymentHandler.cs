using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.Checkout;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed class RetryTripPaymentHandler : ICommandHandler<RetryTripPaymentCommand, RetryTripPaymentResult>
{
    private readonly ITripRepository _tripRepository;
    private readonly TripCheckoutCoordinator _checkoutCoordinator;

    public RetryTripPaymentHandler(ITripRepository tripRepository, TripCheckoutCoordinator checkoutCoordinator)
    {
        _tripRepository = tripRepository;
        _checkoutCoordinator = checkoutCoordinator;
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

        if (trip.Status != TripStatus.PAYMENT_PENDING || trip.PaymentAttemptId is null)
        {
            try
            {
                trip.RetryPayment();
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            await _tripRepository.SaveChangesAsync(cancellationToken);
        }

        var checkout = await _checkoutCoordinator.GetOrStartAsync(trip, restartExhausted: true, cancellationToken);

        return new RetryTripPaymentResult(
            trip.Id,
            trip.Status.ToString(),
            trip.UpdatedAt,
            checkout?.PaymentId,
            checkout?.GetCheckoutUrl(trip.PaymentMethod)
        );
    }
}

