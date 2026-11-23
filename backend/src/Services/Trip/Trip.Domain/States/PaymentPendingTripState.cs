using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

public sealed class PaymentPendingTripState : TripState
{
    internal PaymentPendingTripState() { }

    public override TripStatus Status => TripStatus.PAYMENT_PENDING;

    public override void MarkPaymentSuccessful(Entities.Trip trip, long paymentId)
    {
        trip.SetPaymentSuccess(paymentId, DateTimeOffset.UtcNow);
        trip.TransitionTo(TripStateFactory.Instance.Paid);
    }

    public override void MarkPaymentFailed(Entities.Trip trip, string failureReason)
    {
        trip.SetPaymentFailure(failureReason, DateTimeOffset.UtcNow);
        trip.TransitionTo(TripStateFactory.Instance.PaymentFailed);
    }

    public override void CompleteTrip(Entities.Trip trip)
    {
        trip.SetPaymentSuccess(0, DateTimeOffset.UtcNow);
        trip.TransitionTo(TripStateFactory.Instance.Paid);
    }
}

