using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Payment;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed class RetryTripPaymentHandler : ICommandHandler<RetryTripPaymentCommand, RetryTripPaymentResult>
{
    private readonly ITripRepository _tripRepository;
    private readonly ITripPaymentClient _paymentClient;

    public RetryTripPaymentHandler(ITripRepository tripRepository, ITripPaymentClient paymentClient)
    {
        _tripRepository = tripRepository;
        _paymentClient = paymentClient;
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

        TripCheckout? checkout = null;
        if (trip.PaymentAttemptId is Guid attemptId)
        {
            checkout = await _paymentClient.StartCheckoutAsync(
                trip.Id, trip.PaymentMethod!, trip.Cost, attemptId, cancellationToken);
        }

        return new RetryTripPaymentResult(
            trip.Id,
            trip.Status.ToString(),
            trip.UpdatedAt,
            checkout?.PaymentId,
            checkout?.GetCheckoutUrl(trip.PaymentMethod)
        );
    }
}

