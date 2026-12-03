using BuildingBlocks.SharedKernel.Errors;

namespace Trip.Domain.Errors;

public static class TripErrors
{
    // Trip (1001 - 1019)
    public static readonly ErrorCode NotFound = new(
        1001,
        "Trip not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode InvalidStatusTransition = new(
        1002,
        "Invalid trip status transition.",
        ErrorType.Validation
    );

    public static readonly ErrorCode AlreadyCompleted = new(
        1003,
        "Trip has already been completed.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode AlreadyCancelled = new(
        1004,
        "Trip has already been cancelled.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidCost = new(
        1005,
        "Trip cost must be non-negative.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidCoordinates = new(
        1006,
        "Invalid pickup or dropoff coordinates.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidDriverId = new(
        1007,
        "Driver ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode MatchingPricingUnavailable = new(
        1008, "Matching and Pricing Service is currently unavailable.", ErrorType.Internal);

    public static readonly ErrorCode PaymentServiceUnavailable = new(
        1009, "Payment checkout is currently unavailable. Retry the trip action.", ErrorType.Internal);

    public static readonly ErrorCode PaymentCheckoutConflict = new(
        1010, "The requested payment conflicts with this trip's checkout.", ErrorType.Conflict);

    public static readonly ErrorCode InvalidPaymentMethod = new(
        1011, "This payment method is not available.", ErrorType.Validation);

    public static readonly ErrorCode ConcurrentStatusChange = new(
        1012, "Trip status changed concurrently. Reload the trip and retry.", ErrorType.Conflict)
        { IsTransient = true };

    public static readonly ErrorCode PaymentCheckoutRejected = new(
        1013, "Payment Service rejected the checkout.", ErrorType.Validation);

    public static readonly ErrorCode DriverReleaseRejected = new(
        1014, "Matching and Pricing Service rejected the driver release.", ErrorType.Conflict);

    public static readonly ErrorCode QuoteChanged = new(
        1015, "The quoted fare or pricing method changed. Review the saved quote before confirming.", ErrorType.Conflict);

    public static readonly ErrorCode InvalidQuoteExpectation = new(
        1016, "Provide the expected fare and a valid pricing method together.", ErrorType.Validation);

    public static readonly ErrorCode CompensationRequiresPayment = new(
        1017, "Only a trip with a confirmed payment can request compensation.", ErrorType.Conflict);

    public static readonly ErrorCode QuotePending = new(
        1018, "The trip does not have a fare quote yet.", ErrorType.Conflict);

    public static readonly ErrorCode MatchingRequestRejected = new(
        1019, "Matching and Pricing Service could not fulfil the quote or dispatch request.", ErrorType.Conflict);

    // Rider (1020 - 1029)
    public static readonly ErrorCode RiderNotFound = new(
        1020,
        "Rider not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode RiderAlreadyExists = new(
        1021,
        "Rider with this phone number already exists.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidPhoneNumber = new(
        1022,
        "Invalid phone number.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidDateOfBirth = new(
        1023,
        "Date of birth cannot be in the future.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidFullName = new(
        1024,
        "Full name cannot be empty.",
        ErrorType.Validation
    );
}

