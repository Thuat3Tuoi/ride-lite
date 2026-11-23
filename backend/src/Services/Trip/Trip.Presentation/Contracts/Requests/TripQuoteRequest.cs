using System.ComponentModel.DataAnnotations;

namespace Trip.Presentation.Contracts.Requests;

public sealed class TripQuoteRequest
{
    [Range(-90, 90, ErrorMessage = "PickupLatitude must be between -90 and 90.")]
    public decimal PickupLatitude { get; init; }

    [Range(-180, 180, ErrorMessage = "PickupLongitude must be between -180 and 180.")]
    public decimal PickupLongitude { get; init; }

    [Range(-90, 90, ErrorMessage = "DropoffLatitude must be between -90 and 90.")]
    public decimal DropoffLatitude { get; init; }

    [Range(-180, 180, ErrorMessage = "DropoffLongitude must be between -180 and 180.")]
    public decimal DropoffLongitude { get; init; }
}

