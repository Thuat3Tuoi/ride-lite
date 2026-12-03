using BuildingBlocks.SharedKernel.Errors;

namespace Payment.Domain.Errors;

public static class PaymentErrors
{
    // Payment (2001 - 2009)
    public static readonly ErrorCode NotFound = new(
        2001,
        "Payment not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode AlreadyExists = new(
        2002,
        "Payment already exists.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidAmount = new(
        2003,
        "Payment amount is invalid.",
        ErrorType.Validation
    );

    public static readonly ErrorCode DuplicateIdempotencyKey = new(
        2004,
        "A transaction with the specified idempotency key already exists.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode InvalidCheckoutState = new(
        2007,
        "The payment or trip is not in a state that permits this operation.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode CheckoutConfirmationRequired = new(
        2008,
        "Use the confirmation flow for the selected payment method.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode CheckoutUnavailable = new(
        2009,
        "The payment method or trip service is currently unavailable.",
        ErrorType.Internal
    );

    // Refund (2010 - 2019)
    public static readonly ErrorCode RefundNotFound = new(
        2010,
        "Refund not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode DuplicateRefundIdempotencyKey = new(
        2011,
        "A refund with the specified idempotency key already exists.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode PaymentNotRefundable = new(
        2014,
        "Only a successful payment can be refunded.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode RefundAmountExceedsBalance = new(
        2015,
        "The refund amount exceeds the remaining refundable balance.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode RefundConcurrentUpdate = new(
        2016,
        "The refundable balance is being updated. Retry the refund request.",
        ErrorType.Conflict
    ) { IsTransient = true };

    public static readonly ErrorCode InvalidRefundState = new(
        2017,
        "The refund is not in a state that permits this operation.",
        ErrorType.Conflict
    );

    public static readonly ErrorCode RefundProviderEvidenceRequired = new(
        2018, "This refund requires confirmed evidence from the payment provider.", ErrorType.Conflict);

    public static readonly ErrorCode RefundVoidNotEligible = new(
        2019, "SePay card void confirmation requires a fully collected card payment and a full reversal.", ErrorType.Conflict);

    public static readonly ErrorCode RefundReceiptMismatch = new(
        2020, "The settlement receipt does not match the online refund.", ErrorType.Conflict);

    public static readonly ErrorCode RefundReceiptAlreadyUsed = new(
        2021, "This settlement receipt has already been used for a refund.", ErrorType.Conflict);

    public static readonly ErrorCode SePayV2RefundRejected = new(
        2022, "SePay did not accept this refund request. Check the linked account and refundable balance.", ErrorType.Conflict);

    // LedgerEntry (2050 - 2059)
    public static readonly ErrorCode LedgerEntryNotFound = new(
        2050,
        "Ledger entry not found.",
        ErrorType.NotFound
    );

    public static readonly ErrorCode DuplicateLedgerEntryRef = new(
        2051,
        "Ledger entry reference already exists.",
        ErrorType.Conflict
    );

    // Validation
    public static readonly ErrorCode InvalidParameters = new(
        2000,
        "Invalid payment parameters.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidTripId = new(
        2005,
        "Trip ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidPaymentId = new(
        2006,
        "Payment ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidRefundId = new(
        2012,
        "Refund ID must be a positive value.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidReason = new(
        2013,
        "Refund reason cannot be empty.",
        ErrorType.Validation
    );

    public static readonly ErrorCode PaymentMethodUnsupported = new(
        2024,
        "This payment method is not supported.",
        ErrorType.Validation
    );

    public static readonly ErrorCode InvalidLedgerEntryId = new(
        2052,
        "Ledger entry ID must be a positive value.",
        ErrorType.Validation
    );
}

