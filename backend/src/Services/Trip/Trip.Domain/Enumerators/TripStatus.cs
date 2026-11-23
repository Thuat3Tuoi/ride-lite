namespace Trip.Domain.Enumerators;

public enum TripStatus
{
    REQUESTED,
    SEARCHING_DRIVER,
    DRIVER_ACCEPTED,
    DRIVER_ARRIVED,
    IN_PROGRESS,
    PAYMENT_PENDING,
    PAID,
    PAYMENT_FAILED,
    COMPLETED,
    CANCELLED,
    NO_DRIVER_FOUND
}
