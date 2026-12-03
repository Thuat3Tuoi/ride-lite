using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RideLite.Security.Authorization;
using Trip.Application.Abstractions.Data;
using Trip.Domain.Entities;

namespace Trip.Presentation.Controllers;

[ApiController]
[Authorize(Roles = RideLiteAccess.Operator)]
[Route("trips/{tripId:long:min(1)}/compensation")]
public sealed class TripCompensationController(ITripCompensationRepository compensations) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CompensationResponse>> RequestCompensation(long tripId, CancellationToken cancellationToken)
    {
        var row = await compensations.RequestAsync(tripId, cancellationToken);
        return Accepted(ToResponse(row));
    }

    [HttpGet]
    public async Task<ActionResult<CompensationResponse>> Get(long tripId, CancellationToken cancellationToken)
    {
        var row = await compensations.GetAsync(tripId, cancellationToken);
        return row is null ? NotFound() : Ok(ToResponse(row));
    }

    private static CompensationResponse ToResponse(TripCompensation row) => new(
        row.Id, row.TripId, row.PaymentId, row.Amount, row.RefundId,
        row.CompletedAt.HasValue ? "Completed" : row.FailedAt.HasValue ? "Failed"
            : row.RefundId.HasValue ? "AwaitingRefundEvidence" : "Requested",
        row.RequestedAt, row.CompletedAt, row.FailedAt);

    public sealed record CompensationResponse(Guid Id, long TripId, long PaymentId, decimal Amount, long? RefundId,
        string Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt, DateTimeOffset? FailedAt = null);
}
