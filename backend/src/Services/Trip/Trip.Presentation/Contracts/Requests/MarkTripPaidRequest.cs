using System.ComponentModel.DataAnnotations;

namespace Trip.Presentation.Contracts.Requests;

public sealed class MarkTripPaidRequest
{
    [Range(1, long.MaxValue, ErrorMessage = "PaymentId must be greater than 0.")]
    public long PaymentId { get; init; }
}

