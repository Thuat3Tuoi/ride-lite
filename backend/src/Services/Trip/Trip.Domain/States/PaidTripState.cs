using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

public sealed class PaidTripState : TripState
{
    internal PaidTripState() { }

    public override TripStatus Status => TripStatus.PAID;

    public override void CompleteTrip(Entities.Trip trip)
    {
        if (trip.PaymentId is not > 0 || trip.PaidAt is null)
        {
            throw new InvalidOperationException("Cannot complete a trip without a confirmed payment.");
        }

        var now = DateTimeOffset.UtcNow;
        trip.TransitionTo(TripStateFactory.Instance.Completed);
        trip.SetCompletedAt(now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)));
    }
}

