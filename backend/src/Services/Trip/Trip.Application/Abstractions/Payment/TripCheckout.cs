using Trip.Domain.Enumerators;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Abstractions.Payment;

public sealed record TripCheckout(long PaymentId, string? CheckoutUrl)
{
    public static TripCheckout? FromTrip(TripEntity trip)
    {
        var checkout = trip.CheckoutRetry;
        if ((trip.PaymentId ?? checkout?.CheckoutPaymentId) is not long id)
        {
            return null;
        }

        var url = trip.Status == TripStatus.PAYMENT_PENDING && checkout?.AwaitingPayment == true
            && trip.PaymentMethod is not (null or TripPaymentMethods.Cash)
            ? $"/api/payments/{id}/checkout"
            : null;
        return new TripCheckout(id, url);
    }
}
