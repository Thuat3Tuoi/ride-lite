using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

public sealed class RequestedTripState : TripState
{
    internal RequestedTripState() { }

    public override TripStatus Status => TripStatus.REQUESTED;

    public override void ConfirmQuote(Entities.Trip trip)
    {
        if (trip.Cost is null)
        {
            throw new InvalidOperationException("The trip does not have a fare quote yet.");
        }

        trip.TransitionTo(TripStateFactory.Instance.SearchingDriver);
    }

    public override void RejectQuote(Entities.Trip trip, string? reason = null)
    {
        trip.SetCancellation(
            CancelledBy.RIDER,
            string.IsNullOrWhiteSpace(reason) ? "Rider rejected estimated fare quote." : reason.Trim(),
            DateTimeOffset.UtcNow
        );
        trip.TransitionTo(TripStateFactory.Instance.Cancelled);
    }

    public override void Cancel(Entities.Trip trip, CancelledBy cancelledBy, string? reason)
    {
        trip.SetCancellation(cancelledBy, reason, DateTimeOffset.UtcNow);
        trip.TransitionTo(TripStateFactory.Instance.Cancelled);
    }
}

