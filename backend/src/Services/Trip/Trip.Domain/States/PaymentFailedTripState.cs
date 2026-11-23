using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

public sealed class PaymentFailedTripState : TripState
{
    internal PaymentFailedTripState() { }

    public override TripStatus Status => TripStatus.PAYMENT_FAILED;

    public override void RetryPayment(Entities.Trip trip)
    {
        trip.TransitionTo(TripStateFactory.Instance.PaymentPending);
    }

    public override void MarkPaymentSuccessful(Entities.Trip trip, long paymentId)
    {
        trip.SetPaymentSuccess(paymentId, DateTimeOffset.UtcNow);
        trip.TransitionTo(TripStateFactory.Instance.Paid);
    }
}

