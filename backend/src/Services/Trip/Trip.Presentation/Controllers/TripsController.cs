using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.Trip.Commands.AcceptTripDriver;
using Trip.Application.Features.Trip.Commands.CancelTrip;
using Trip.Application.Features.Trip.Commands.CompleteTrip;
using Trip.Application.Features.Trip.Commands.ConfirmTripQuote;
using Trip.Application.Features.Trip.Commands.CreateTrip;
using Trip.Application.Features.Trip.Commands.DriverArrive;
using Trip.Application.Features.Trip.Commands.DropOffTrip;
using Trip.Application.Features.Trip.Commands.MarkNoDriverFound;
using Trip.Application.Features.Trip.Commands.MarkTripPaid;
using Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;
using Trip.Application.Features.Trip.Commands.RejectTripQuote;
using Trip.Application.Features.Trip.Commands.RetryTripPayment;
using Trip.Application.Features.Trip.Commands.StartTrip;
using Trip.Application.Features.Trip.Queries.GetTripById;
using Trip.Application.Features.Trip.Queries.GetTripQuote;
using Trip.Application.Features.Trip.Queries.GetTripsByDriverId;
using Trip.Application.Features.Trip.Queries.GetTripsByRiderId;
using Trip.Application.Features.Trip.Queries.GetTripsByStatus;
using Trip.Domain.Enumerators;
using Trip.Presentation.Contracts.Requests;
using Trip.Presentation.Contracts.Responses;

namespace Trip.Presentation.Controllers;

[ApiController]
[Route("trips")]
public sealed class TripsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(TripResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<TripResponse>> Create(
        [FromBody] CreateTripRequest request,
        [FromServices] ICommandHandler<CreateTripCommand, CreateTripResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CreateTripCommand(
            request.RiderId,
            request.PickupAddress,
            request.PickupLatitude,
            request.PickupLongitude,
            request.DropoffAddress,
            request.DropoffLatitude,
            request.DropoffLongitude,
            request.ClientFare,
            request.AutoConfirmQuote
        );

        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new TripResponse(
            result.Id,
            result.DriverId,
            result.RiderId,
            result.PickupAddress,
            result.PickupLatitude,
            result.PickupLongitude,
            result.DropoffAddress,
            result.DropoffLatitude,
            result.DropoffLongitude,
            result.Cost,
            result.Status,
            result.CreatedAt,
            result.UpdatedAt,
            DispatchPending: result.DispatchPending ? true : null
        );

        return Created(Url.Action(nameof(GetById), new { id = result.Id }), response);
    }

    [HttpPost("~/trip-quotes")]
    [ProducesResponseType(typeof(GetTripQuoteResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<GetTripQuoteResult>> GetQuote(
        [FromBody] TripQuoteRequest request,
        [FromServices] IQueryHandler<GetTripQuoteQuery, GetTripQuoteResult> handler,
        CancellationToken cancellationToken)
    {
        var query = new GetTripQuoteQuery(
            request.PickupLatitude,
            request.PickupLongitude,
            request.DropoffLatitude,
            request.DropoffLongitude
        );

        var result = await handler.HandleAsync(query, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:long}/confirm-quote")]
    [ProducesResponseType(typeof(ConfirmTripQuoteResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ConfirmQuote(
        long id,
        [FromServices] ICommandHandler<ConfirmTripQuoteCommand, ConfirmTripQuoteResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new ConfirmTripQuoteCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/reject-quote")]
    [ProducesResponseType(typeof(RejectTripQuoteResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RejectQuote(
        long id,
        [FromBody] RejectTripQuoteRequest? request,
        [FromServices] ICommandHandler<RejectTripQuoteCommand, RejectTripQuoteResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new RejectTripQuoteCommand(id, request?.Reason);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(TripResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TripResponse>> GetById(
        long id,
        [FromServices] IQueryHandler<GetTripByIdQuery, GetTripByIdResult> handler,
        CancellationToken cancellationToken)
    {
        var query = new GetTripByIdQuery(id);
        var result = await handler.HandleAsync(query, cancellationToken);

        return Ok(MapToResponse(result));
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<TripResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<TripResponse>>> GetTrips(
        [FromQuery] long? riderId,
        [FromQuery] long? driverId,
        [FromQuery] TripStatus? status,
        [FromServices] IQueryHandler<GetTripsByRiderIdQuery, GetTripsByRiderIdResult> riderHandler,
        [FromServices] IQueryHandler<GetTripsByDriverIdQuery, GetTripsByDriverIdResult> driverHandler,
        [FromServices] IQueryHandler<GetTripsByStatusQuery, GetTripsByStatusResult> statusHandler,
        CancellationToken cancellationToken)
    {
        var trips = (riderId, driverId, status) switch
        {
            (long id, null, null) =>
                (await riderHandler.HandleAsync(new GetTripsByRiderIdQuery(id), cancellationToken)).Items,
            (null, long id, null) =>
                (await driverHandler.HandleAsync(new GetTripsByDriverIdQuery(id), cancellationToken)).Items,
            (null, null, TripStatus value) =>
                (await statusHandler.HandleAsync(new GetTripsByStatusQuery(value), cancellationToken)).Items,
            _ => null
        };

        if (trips is null)
        {
            return BadRequest(new { message = "Specify exactly one of riderId, driverId, or status." });
        }

        return Ok(trips.Select(MapToResponse).ToList());
    }

    [HttpPost("{id:long}/accept-driver")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AcceptDriver(
        long id,
        [FromBody] AcceptTripDriverRequest request,
        [FromServices] ICommandHandler<AcceptTripDriverCommand, AcceptTripDriverResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new AcceptTripDriverCommand(id, request.DriverId);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/driver-arrived")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DriverArrived(
        long id,
        [FromServices] ICommandHandler<DriverArriveCommand, DriverArriveResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new DriverArriveCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/start")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> StartTrip(
        long id,
        [FromServices] ICommandHandler<StartTripCommand, StartTripResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new StartTripCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/dropoff")]
    [ProducesResponseType(typeof(DropOffTripResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DropOff(
        long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DropOffTripRequest? request,
        [FromServices] ICommandHandler<DropOffTripCommand, DropOffTripResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new DropOffTripCommand(id, request?.PaymentMethod);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/mark-paid")]
    [ProducesResponseType(typeof(MarkTripPaidResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkPaid(
        long id,
        [FromBody] MarkTripPaidRequest request,
        [FromServices] ICommandHandler<MarkTripPaidCommand, MarkTripPaidResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new MarkTripPaidCommand(id, request.PaymentId);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/payment-failed")]
    [ProducesResponseType(typeof(MarkTripPaymentFailedResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> PaymentFailed(
        long id,
        [FromBody] MarkTripPaymentFailedRequest request,
        [FromServices] ICommandHandler<MarkTripPaymentFailedCommand, MarkTripPaymentFailedResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new MarkTripPaymentFailedCommand(id, request.Reason);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/retry-payment")]
    [ProducesResponseType(typeof(RetryTripPaymentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RetryPayment(
        long id,
        [FromServices] ICommandHandler<RetryTripPaymentCommand, RetryTripPaymentResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new RetryTripPaymentCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/complete")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CompleteTrip(
        long id,
        [FromServices] ICommandHandler<CompleteTripCommand, CompleteTripResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CompleteTripCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/cancel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelTrip(
        long id,
        [FromBody] CancelTripRequest request,
        [FromServices] ICommandHandler<CancelTripCommand, CancelTripResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CancelTripCommand(id, request.CancelledBy, request.Reason);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("{id:long}/no-driver")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkNoDriver(
        long id,
        [FromServices] ICommandHandler<MarkNoDriverFoundCommand, MarkNoDriverFoundResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new MarkNoDriverFoundCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        return Ok(result);
    }

    private static TripResponse MapToResponse(GetTripByIdResult result)
    {
        return new TripResponse(
            result.Id,
            result.DriverId,
            result.RiderId,
            result.PickupAddress,
            result.PickupLatitude,
            result.PickupLongitude,
            result.DropoffAddress,
            result.DropoffLatitude,
            result.DropoffLongitude,
            result.Cost,
            result.Status,
            result.CreatedAt,
            result.UpdatedAt,
            result.AcceptedAt,
            result.DriverArrivedAt,
            result.StartedAt,
            result.CompletedAt,
            result.CancelledAt,
            result.CancelledBy,
            result.CancelReason
        );
    }
}
