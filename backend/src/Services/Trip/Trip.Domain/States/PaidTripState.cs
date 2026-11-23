using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

public sealed class PaidTripState : TripState
{
    internal PaidTripState() { }

    public override TripStatus Status => TripStatus.PAID;
}

