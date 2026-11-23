using Trip.Domain.Enumerators;

namespace Trip.Domain.States;

/// <summary>
/// Factory pattern implementation for managing and instantiating TripState instances.
/// Utilizes the Flyweight pattern internally to cache stateless State singletons.
/// </summary>
public sealed class TripStateFactory : ITripStateFactory
{
    private static readonly Lazy<TripStateFactory> _lazyInstance = new(() => new TripStateFactory());

    /// <summary>
    /// Global singleton instance of the factory.
    /// </summary>
    public static TripStateFactory Instance => _lazyInstance.Value;

    private readonly RequestedTripState _requested;
    private readonly SearchingDriverTripState _searchingDriver;
    private readonly DriverAcceptedTripState _driverAccepted;
    private readonly DriverArrivedTripState _driverArrived;
    private readonly InProgressTripState _inProgress;
    private readonly PaymentPendingTripState _paymentPending;
    private readonly PaidTripState _paid;
    private readonly PaymentFailedTripState _paymentFailed;
    private readonly CompletedTripState _completed;
    private readonly CancelledTripState _cancelled;
    private readonly NoDriverFoundTripState _noDriverFound;

    public TripStateFactory()
    {
        _requested = new RequestedTripState();
        _searchingDriver = new SearchingDriverTripState();
        _driverAccepted = new DriverAcceptedTripState();
        _driverArrived = new DriverArrivedTripState();
        _inProgress = new InProgressTripState();
        _paymentPending = new PaymentPendingTripState();
        _paid = new PaidTripState();
        _paymentFailed = new PaymentFailedTripState();
        _completed = new CompletedTripState();
        _cancelled = new CancelledTripState();
        _noDriverFound = new NoDriverFoundTripState();
    }

    public TripState Requested => _requested;
    public TripState SearchingDriver => _searchingDriver;
    public TripState DriverAccepted => _driverAccepted;
    public TripState DriverArrived => _driverArrived;
    public TripState InProgress => _inProgress;
    public TripState PaymentPending => _paymentPending;
    public TripState Paid => _paid;
    public TripState PaymentFailed => _paymentFailed;
    public TripState Completed => _completed;
    public TripState Cancelled => _cancelled;
    public TripState NoDriverFound => _noDriverFound;

    /// <summary>
    /// Creates or resolves the corresponding TripState for the given TripStatus.
    /// </summary>
    public TripState GetState(TripStatus status) => status switch
    {
        TripStatus.REQUESTED => _requested,
        TripStatus.SEARCHING_DRIVER => _searchingDriver,
        TripStatus.DRIVER_ACCEPTED => _driverAccepted,
        TripStatus.DRIVER_ARRIVED => _driverArrived,
        TripStatus.IN_PROGRESS => _inProgress,
        TripStatus.PAYMENT_PENDING => _paymentPending,
        TripStatus.PAID => _paid,
        TripStatus.PAYMENT_FAILED => _paymentFailed,
        TripStatus.COMPLETED => _completed,
        TripStatus.CANCELLED => _cancelled,
        TripStatus.NO_DRIVER_FOUND => _noDriverFound,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, $"Unsupported trip status: {status}")
    };
}
