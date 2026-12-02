using BuildingBlocks.SharedKernel.Errors;

namespace MatchingPricing.Domain.Errors;

public static class MatchingPricingErrors
{
    // Driver (3001 - 3019)
    public static readonly ErrorCode DriverNotFound = new(
        3001,
        "Driver not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode DriverAlreadyExists = new(
        3002,
        "Driver with this phone number already exists.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidPhoneNumber = new(
        3003,
        "Invalid phone number.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidCoordinates = new(
        3004,
        "Invalid latitude or longitude coordinates.",
        ErrorType.Validation
    );

    public static readonly ErrorCode DriverNotAvailable = new(
        3005,
        "Driver is not available.",
        ErrorType.Validation
    );

    public static readonly ErrorCode DriverAvailabilityConflict = new(
        3011,
        "The driver is assigned to a trip or their availability has changed.",
        ErrorType.Conflict
    );

    // Assignment (3020 - 3039)
    public static readonly ErrorCode AssignmentNotFound = new(
        3020,
        "Driver assignment not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode AssignmentExpired = new(
        3021,
        "Assignment offer has expired.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode TripAlreadyAssigned = new(
        3022,
        "Trip has already been assigned to another driver.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidAssignmentStatusTransition = new(
        3023,
        "Invalid assignment status transition.",
        ErrorType.Validation
    );

    public static readonly ErrorCode DriverMismatch = new(
        3024,
        "Driver does not match the assignment offer.",
        ErrorType.Forbidden
    );

    public static readonly ErrorCode TripNotSearching = new(
        3026,
        "Trip is no longer accepting driver offers.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode TripServiceUnavailable = new(
        3027,
        "Trip Service is unavailable.",
        ErrorType.Internal
    );

    public static readonly ErrorCode DriverAlreadyOffered = new(
        3028,
        "This driver has already received an offer for this trip.",
        ErrorType.Conflict
    );

    // Validation (3000, 3006 - 3010, 3025)
    public static readonly ErrorCode InvalidParameters = new(
        3000,
        "Invalid parameters.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidFullName = new(
        3006,
        "Full name cannot be empty.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidDateOfBirth = new(
        3007,
        "Date of birth cannot be in the future.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidDriverId = new(
        3008,
        "Driver ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidTripId = new(
        3009,
        "Trip ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidRadius = new(
        3010,
        "Search radius must be greater than zero.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidAssignmentId = new(
        3025,
        "Assignment ID must be a positive value.",
        ErrorType.Validation
    );
}

