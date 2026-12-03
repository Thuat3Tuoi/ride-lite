using Payment.Domain.Enumerators;

namespace Payment.Domain.Entities;

public sealed class Payment
{
    public long Id { get; private set; }
    public long TripId { get; private set; }
    public string PaymentMethod { get; private set; } = null!;
    public string? ProviderCode { get; private set; }
    public string? ProviderTransactionId { get; private set; }
    public string? ProviderOrderId { get; private set; }
    public string? ProviderTransactionRecordId { get; private set; }
    public Guid? SePayBankAccountId { get; private set; }
    public string? SePayVirtualAccount { get; private set; }
    public string? SePayQrUrl { get; private set; }
    public string? GatewayToken { get; private set; }
    public Guid? CompensationId { get; private set; }
    public bool IsTripCheckout { get; private set; }
    public string? InvoiceNumber { get; private set; }
    // Retain the original bank-transfer details on historical payments.
    public string? TransferCode { get; private set; }
    public string? TransferBank { get; private set; }
    public string? TransferGateway { get; private set; }
    public string? TransferAccountNumber { get; private set; }
    public decimal Amount { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyCollection<Refund> Refunds => _refunds.AsReadOnly();
    private readonly List<Refund> _refunds = [];

    private Payment() { }

    public static Payment Create(
        long tripId,
        string paymentMethod,
        decimal amount,
        string? idempotencyKey = null,
        string? providerCode = null)
    {
        if (tripId <= 0)
            throw new ArgumentException("TripId must be a positive value.");

        if (string.IsNullOrWhiteSpace(paymentMethod))
            throw new ArgumentException("Payment method is required.");

        paymentMethod = paymentMethod.Trim().ToUpperInvariant();

        if (amount <= 0)
            throw new ArgumentException("Payment amount must be greater than zero.");

        if (idempotencyKey is not null)
        {
            idempotencyKey = idempotencyKey.Trim();

            if (idempotencyKey.Length > 128)
                throw new ArgumentException("IdempotencyKey cannot exceed 128 characters.");
        }

        var now = DateTimeOffset.UtcNow;

        return new Payment
        {
            TripId = tripId,
            PaymentMethod = paymentMethod,
            ProviderCode = providerCode,
            Amount = amount,
            IdempotencyKey = idempotencyKey,
            Status = PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void LinkCompensation(Guid compensationId)
    {
        if (compensationId == Guid.Empty || CompensationId is Guid existing && existing != compensationId)
        {
            throw new InvalidOperationException("Conflicting trip compensation.");
        }

        CompensationId = compensationId;
    }

    public void ConfigureTripCheckout(string? invoiceNumber = null)
    {
        IsTripCheckout = true;
        InvoiceNumber = invoiceNumber;
    }

    public void ConfigureSePayV2Checkout(Guid bankAccountId, string invoiceNumber)
    {
        ConfigureTripCheckout(invoiceNumber);
        SePayBankAccountId = bankAccountId;
    }

    public void RecordSePayV2Order(string orderId, string virtualAccount, string qrUrl)
    {
        ProviderOrderId = orderId;
        SePayVirtualAccount = virtualAccount;
        SePayQrUrl = qrUrl;
    }

    public void RecordSePayReferences(string? orderId, string? transactionRecordId)
    {
        ProviderOrderId = orderId;
        ProviderTransactionRecordId = transactionRecordId;
    }

    public void MarkSucceeded(
        string providerTransactionId,
        string? gatewayToken = null)
    {
        if (Status != PaymentStatus.Pending && Status != PaymentStatus.Processing)
            throw new InvalidOperationException($"Cannot mark a payment as succeeded when status is '{Status}'.");

        if (string.IsNullOrWhiteSpace(providerTransactionId))
            throw new ArgumentException("Provider transaction ID cannot be empty.");

        providerTransactionId = providerTransactionId.Trim();

        if (providerTransactionId.Length > 128)
            throw new ArgumentException("Provider transaction ID cannot exceed 128 characters.");

        if (gatewayToken is not null && gatewayToken.Length > 255)
            throw new ArgumentException("Gateway token cannot exceed 255 characters.");

        ProviderTransactionId = providerTransactionId;
        GatewayToken = gatewayToken;
        Status = PaymentStatus.Succeeded;
        var now = DateTimeOffset.UtcNow;
        // PostgreSQL keeps microseconds. Return the same timestamp on retries.
        var persistedTime = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        PaidAt = persistedTime;
        UpdatedAt = persistedTime;
    }

    public void MarkProcessing()
    {
        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException($"Cannot mark a payment as processing when status is '{Status}'.");

        Status = PaymentStatus.Processing;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkFailed()
    {
        if (Status is PaymentStatus.Succeeded or PaymentStatus.Canceled)
            throw new InvalidOperationException($"Cannot mark a payment as failed when status is '{Status}'.");

        Status = PaymentStatus.Failed;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Cancel()
    {
        if (Status is PaymentStatus.Succeeded or PaymentStatus.Failed)
            throw new InvalidOperationException($"Cannot cancel a payment when status is '{Status}'.");

        Status = PaymentStatus.Canceled;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
