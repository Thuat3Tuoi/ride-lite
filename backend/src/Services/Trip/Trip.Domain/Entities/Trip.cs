using Trip.Domain.Enumerators;
using Trip.Domain.States;

namespace Trip.Domain.Entities;

public sealed class Trip
{
    private TripState? _state;

    public long Id { get; private set; }
    public long? DriverId { get; private set; }
    public long RiderId { get; private set; }
    public string PickupAddress { get; private set; } = string.Empty;
    public decimal PickupLatitude { get; private set; }
    public decimal PickupLongitude { get; private set; }
    public string DropoffAddress { get; private set; } = string.Empty;
    public decimal DropoffLatitude { get; private set; }
    public decimal DropoffLongitude { get; private set; }
    public decimal? Cost { get; private set; }
    public string? PricingMethod { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? QuoteConfirmedAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? DriverArrivedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? DroppedOffAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public long? PaymentId { get; private set; }
    public string? PaymentMethod { get; private set; }
    public Guid? PaymentAttemptId { get; private set; }
    public TripCheckoutRetry? CheckoutRetry { get; private set; }
    public TripDriverRelease? DriverRelease { get; private set; }
    public string? PaymentFailureReason { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public CancelledBy? CancelledBy { get; private set; }
    public string? CancelReason { get; private set; }
    public TripStatus Status { get; private set; }

    public TripState State => _state ??= TripStateFactory.Instance.GetState(Status);

    public Rider? Rider { get; private set; }

    private Trip() { }

    public static Trip Create(
        long riderId,
        string pickupAddress,
        decimal pickupLatitude,
        decimal pickupLongitude,
        string dropoffAddress,
        decimal dropoffLatitude,
        decimal dropoffLongitude,
        decimal? cost,
        bool autoConfirmQuote = true,
        string? pricingMethod = null)
    {
        if (riderId <= 0)
            throw new ArgumentException("Rider ID must be a positive value.");

        ValidateAddress(pickupAddress, "Pickup");
        ValidateAddress(dropoffAddress, "Dropoff");
        ValidateCoordinates(pickupLatitude, pickupLongitude, "Pickup");
        ValidateCoordinates(dropoffLatitude, dropoffLongitude, "Dropoff");

        if (cost < 0)
            throw new ArgumentException("Trip cost must be non-negative.");

        var now = DateTimeOffset.UtcNow;

        var trip = new Trip
        {
            RiderId = riderId,
            PickupAddress = pickupAddress.Trim(),
            PickupLatitude = pickupLatitude,
            PickupLongitude = pickupLongitude,
            DropoffAddress = dropoffAddress.Trim(),
            DropoffLatitude = dropoffLatitude,
            DropoffLongitude = dropoffLongitude,
            Cost = cost,
            PricingMethod = pricingMethod,
            Status = TripStatus.REQUESTED,
            _state = TripStateFactory.Instance.Requested,
            CreatedAt = now,
            UpdatedAt = now
        };

        if (autoConfirmQuote)
        {
            trip.ConfirmQuote();
        }

        return trip;
    }

    public void ConfirmQuote()
    {
        State.ConfirmQuote(this);
        QuoteConfirmedAt = DateTimeOffset.UtcNow;
    }

    public void RecordQuote(decimal cost, string pricingMethod)
    {
        if (Status != TripStatus.REQUESTED || Cost is not null)
        {
            throw new InvalidOperationException("Only a requested trip without a quote can receive one.");
        }

        if (cost < 0)
        {
            throw new ArgumentException("Trip cost must be non-negative.", nameof(cost));
        }

        Cost = cost;
        PricingMethod = pricingMethod;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RejectQuote(string? reason = null)
    {
        State.RejectQuote(this, reason);
    }

    public void AcceptDriver(long driverId)
    {
        State.AcceptDriver(this, driverId);
    }

    public void DriverArrive()
    {
        State.DriverArrive(this);
    }

    public void StartTrip()
    {
        State.StartTrip(this);
    }

    public void DropOff(string? paymentMethod = null)
    {
        State.DropOff(this);
        ScheduleDriverRelease();
        PaymentMethod = paymentMethod;
        if (paymentMethod is not null)
        {
            PaymentAttemptId = Guid.NewGuid();
            CheckoutRetry = new TripCheckoutRetry();
        }
    }

    public void MarkPaymentSuccessful(long paymentId)
    {
        State.MarkPaymentSuccessful(this, paymentId);
    }

    public void MarkPaymentFailed(string reason)
    {
        State.MarkPaymentFailed(this, reason);
    }

    public void RetryPayment()
    {
        State.RetryPayment(this);
        if (PaymentMethod is not null)
        {
            PaymentAttemptId = Guid.NewGuid();
            CheckoutRetry ??= new TripCheckoutRetry();
            CheckoutRetry.StartNewCheckout();
        }
    }

    public void CompleteTrip()
    {
        State.CompleteTrip(this);
    }

    public void Cancel(CancelledBy cancelledBy, string? reason = null)
    {
        State.Cancel(this, cancelledBy, reason);
        ScheduleDriverRelease();
    }

    private void ScheduleDriverRelease()
    {
        if (DriverId is not null)
        {
            DriverRelease ??= new TripDriverRelease();
        }
    }

    public void MarkNoDriverFound()
    {
        State.MarkNoDriverFound(this);
    }

    internal void SetDriver(long driverId)
    {
        DriverId = driverId;
    }

    internal void SetAcceptedAt(DateTimeOffset acceptedAt)
    {
        AcceptedAt = acceptedAt;
    }

    internal void SetDriverArrivedAt(DateTimeOffset driverArrivedAt)
    {
        DriverArrivedAt = driverArrivedAt;
    }

    internal void SetStartedAt(DateTimeOffset startedAt)
    {
        StartedAt = startedAt;
    }

    internal void SetDroppedOffAt(DateTimeOffset droppedOffAt)
    {
        DroppedOffAt = droppedOffAt;
        UpdatedAt = droppedOffAt;
    }

    internal void CompleteWithPayment(long paymentId)
    {
        if (paymentId <= 0)
        {
            throw new InvalidOperationException("Cannot complete a trip without a confirmed payment.");
        }

        var now = DateTimeOffset.UtcNow;
        var paidAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        PaymentId = paymentId;
        PaidAt = paidAt;
        PaymentFailureReason = null;
        FinishTrip(paidAt);
    }

    internal void SetPaymentFailure(string reason, DateTimeOffset failedAt)
    {
        PaymentFailureReason = reason?.Trim();
        UpdatedAt = failedAt;
    }

    internal void FinishTrip(DateTimeOffset completedAt)
    {
        TransitionTo(TripStateFactory.Instance.Completed);
        CompletedAt = completedAt;
        UpdatedAt = completedAt;
        ScheduleDriverRelease();
    }

    internal void SetCancellation(CancelledBy cancelledBy, string? reason, DateTimeOffset cancelledAt)
    {
        CancelledBy = cancelledBy;
        CancelReason = reason?.Trim();
        CancelledAt = cancelledAt;
        UpdatedAt = cancelledAt;
    }

    internal void TransitionTo(TripState newState)
    {
        _state = newState;
        Status = newState.Status;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static void ValidateAddress(string address, string type)
    {
        if (string.IsNullOrWhiteSpace(address))
            throw new ArgumentException($"{type} address cannot be empty.");

        if (address.Trim().Length > 500)
            throw new ArgumentException($"{type} address cannot exceed 500 characters.");
    }

    private static void ValidateCoordinates(decimal latitude, decimal longitude, string type)
    {
        if (latitude is < -90 or > 90)
            throw new ArgumentException($"{type} latitude must be between -90 and 90.");

        if (longitude is < -180 or > 180)
            throw new ArgumentException($"{type} longitude must be between -180 and 180.");
    }
}
