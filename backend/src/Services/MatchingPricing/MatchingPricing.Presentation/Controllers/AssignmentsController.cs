using System.Diagnostics;
using RideLite.Messaging;
using Microsoft.AspNetCore.Authorization;
using RideLite.Security.Authorization;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Application.Features.Assignment.Commands.AcceptAssignment;
using MatchingPricing.Application.Features.Assignment.Commands.CreateAssignment;
using MatchingPricing.Application.Features.Assignment.Commands.RejectAssignment;
using MatchingPricing.Application.Features.Assignment.Commands.ReleaseDriver;
using MatchingPricing.Application.Features.Assignment.Commands.StartDispatch;
using MatchingPricing.Application.Features.Assignment.Queries;
using MatchingPricing.Application.Features.Assignment.Queries.GetActiveDriverOffers;
using MatchingPricing.Application.Features.Assignment.Queries.GetAssignmentsByTripId;
using MatchingPricing.Presentation.Contracts.Requests;
using MatchingPricing.Presentation.Contracts.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MatchingPricing.Presentation.Controllers;

[ApiController]
[Route("assignments")]
public sealed class AssignmentsController : ControllerBase
{
    [Authorize(Roles = RideLiteAccess.TripService)]
    [HttpPost("~/internal/dispatch/{tripId:long:min(1)}")]
    public async Task<IActionResult> StartDispatch(
        long tripId,
        [FromServices] ICommandHandler<StartDispatchCommand, bool> handler,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await handler.HandleAsync(new StartDispatchCommand(tripId), cancellationToken);
            return NoContent();
        }
        finally
        {
            RideLiteTelemetry.MatchingDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }

    [Authorize(Roles = RideLiteAccess.TripService)]
    [HttpPost("~/internal/dispatch/{tripId:long:min(1)}/release-driver")]
    public async Task<IActionResult> ReleaseDriver(
        long tripId,
        [FromServices] ICommandHandler<ReleaseDriverCommand, bool> handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReleaseDriverCommand(tripId), cancellationToken);
        return NoContent();
    }

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpPost]
    [ProducesResponseType(typeof(DriverAssignmentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DriverAssignmentResponse>> Create(
        [FromBody] CreateAssignmentRequest request,
        [FromServices] ICommandHandler<CreateAssignmentCommand, CreateAssignmentResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CreateAssignmentCommand(request.TripId, request.DriverId, request.OfferDuration);
        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new DriverAssignmentResponse(
            result.Id,
            result.TripId,
            result.DriverId,
            result.Status,
            result.OfferedAt,
            result.ExpiresAt,
            null,
            result.CreatedAt,
            result.CreatedAt
        );

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [Authorize(Roles = RideLiteAccess.Drivers)]
    [HttpPost("{id:long}/accept")]
    [ProducesResponseType(typeof(AcceptAssignmentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Accept(
        long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AcceptAssignmentRequest? request,
        [FromServices] ICommandHandler<AcceptAssignmentCommand, AcceptAssignmentResult> handler,
        CancellationToken cancellationToken)
    {
        var driverId = User.DriverId();
        if (!User.IsOperator() && (driverId is null || (request is not null && request.DriverId != driverId)))
        {
            return Forbid();
        }

        var command = new AcceptAssignmentCommand(id, (request?.DriverId ?? driverId).GetValueOrDefault());
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [Authorize(Roles = RideLiteAccess.Drivers)]
    [HttpPost("{id:long}/reject")]
    [ProducesResponseType(typeof(RejectAssignmentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(
        long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RejectAssignmentRequest? request,
        [FromServices] ICommandHandler<RejectAssignmentCommand, RejectAssignmentResult> handler,
        CancellationToken cancellationToken)
    {
        var driverId = User.DriverId();
        if (!User.IsOperator() && (driverId is null || (request is not null && request.DriverId != driverId)))
        {
            return Forbid();
        }

        var command = new RejectAssignmentCommand(id, (request?.DriverId ?? driverId).GetValueOrDefault());
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [Authorize(Roles = RideLiteAccess.Driver)]
    [HttpGet("me")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(IReadOnlyList<DriverAssignmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<DriverAssignmentResponse>>> GetMyActiveOffers(
        [FromServices] IQueryHandler<GetActiveDriverOffersQuery, IReadOnlyList<AssignmentDto>> handler,
        CancellationToken cancellationToken)
    {
        if (User.DriverId() is not long driverId)
        {
            return Forbid();
        }

        var offers = await handler.HandleAsync(new GetActiveDriverOffersQuery(driverId), cancellationToken);

        return Ok(offers.Select(DriverAssignmentResponse.From).ToList());
    }

    [Authorize(Roles = RideLiteAccess.Drivers)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DriverAssignmentResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DriverAssignmentResponse>>> GetByTripId(
        [FromQuery] long tripId,
        [FromServices] IQueryHandler<GetAssignmentsByTripIdQuery, GetAssignmentsByTripIdResult> handler,
        CancellationToken cancellationToken)
    {
        var driverId = User.DriverId();
        if (!User.IsOperator() && driverId is null)
        {
            return Forbid();
        }

        var query = new GetAssignmentsByTripIdQuery(tripId);
        var result = await handler.HandleAsync(query, cancellationToken);

        var items = User.IsOperator() ? result.Items : result.Items.Where(item => item.DriverId == driverId);
        return Ok(items.Select(DriverAssignmentResponse.From).ToList());
    }
}
