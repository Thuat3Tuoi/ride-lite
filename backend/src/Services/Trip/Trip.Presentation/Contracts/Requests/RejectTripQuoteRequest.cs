using System.ComponentModel.DataAnnotations;

namespace Trip.Presentation.Contracts.Requests;

public sealed class RejectTripQuoteRequest
{
    [StringLength(500, ErrorMessage = "Reason cannot exceed 500 characters.")]
    public string? Reason { get; init; }
}

