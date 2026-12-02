using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using BuildingBlocks.SharedKernel.Retry;
using RideLite.Security.Authorization;
using BuildingBlocks.SharedKernel.Exceptions;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Payment.Commands.CancelPayment;
using Payment.Application.Features.Payment.Commands.CompletePayment;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Application.Features.Payment.Commands.ProcessPayment;
using Payment.Application.Features.Payment.Queries.GetPaymentById;
using Payment.Application.Features.Payment.Queries.GetPaymentByTripId;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Presentation.Checkout;
using Payment.Presentation.Contracts.Requests;
using Payment.Presentation.Contracts.Responses;

namespace Payment.Presentation.Controllers;

[ApiController]
[Route("payments")]
public sealed class PaymentsController(IPaymentRepository paymentRepository, IHttpClientFactory clients) : ControllerBase
{
    private const string GetPaymentRoute = "get-payment";
    private const string CheckoutReturnRoute = "sepay-checkout-return";

    [Authorize(Roles = RideLiteAccess.Users + "," + RideLiteAccess.TripService)]
    [HttpPost]
    [ProducesResponseType(typeof(CreatePaymentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreatePaymentResponse>> Create(
        [FromBody] CreatePaymentRequest request,
        [FromServices] ICommandHandler<CreatePaymentCommand, CreatePaymentResult> handler,
        CancellationToken cancellationToken)
    {
        if (await CheckTripAccessAsync(request.TripId, cancellationToken) is { } denied)
        {
            return denied;
        }

        var command = new CreatePaymentCommand(
            request.TripId,
            request.PaymentMethod,
            request.Amount,
            request.IdempotencyKey
        );

        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new CreatePaymentResponse(
            result.Id,
            result.TripId,
            result.PaymentMethod,
            result.Amount,
            result.Status,
            result.IdempotencyKey,
            result.CreatedAt,
            result.HasOnlineCheckout ? Url.Action(nameof(Checkout), new { id = result.Id }) : null
        );

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [Authorize(Roles = RideLiteAccess.Users)]
    [HttpGet("{id:long}/checkout")]
    public async Task<IActionResult> Checkout(
        long id,
        [FromServices] IPaymentRepository payments,
        [FromServices] CheckoutOptions options,
        [FromServices] LinkGenerator links,
        CancellationToken cancellationToken)
    {
        if (await CheckPaymentAccessAsync(id, cancellationToken) is { } denied)
        {
            return denied;
        }

        var payment = await payments.GetByIdAsync(id, cancellationToken)
            ?? throw new AppException(PaymentErrors.NotFound);

        if (!payment.IsTripCheckout || payment.InvoiceNumber is null
            || payment.Status is not (PaymentStatus.Pending or PaymentStatus.Processing))
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        if (!options.SePayEnabled)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        var returnPath = links.GetPathByRouteValues(HttpContext, CheckoutReturnRoute, values: null, pathBase: "/api")
            ?? throw new InvalidOperationException("Checkout return URL could not be generated.");
        var returnUrl = new Uri(new Uri(options.PublicBaseUrl), returnPath);
        Response.Headers.CacheControl = "no-store";
        return Content(SePayCheckoutForm.Render(payment, options, returnUrl), "text/html; charset=utf-8");
    }

    [AllowAnonymous]
    [HttpGet("checkout-return", Name = CheckoutReturnRoute)]
    public ContentResult CheckoutReturn() => Content(
        "Quay lại ứng dụng RideLite để kiểm tra trạng thái thanh toán.",
        "text/plain; charset=utf-8");

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpPost("{id:long}/confirm-cash")]
    [ProducesResponseType(typeof(CompletePaymentResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CompletePaymentResponse>> ConfirmCash(
        long id,
        [FromServices] CheckoutSettlement settlement,
        CancellationToken cancellationToken)
    {
        var payment = await settlement.ConfirmCashAsync(id, cancellationToken);
        return Ok(new CompletePaymentResponse(
            payment.Id, payment.Status.ToString(), payment.ProviderTransactionId!,
            payment.GatewayToken, payment.PaidAt, payment.UpdatedAt));
    }

    [Authorize(Roles = RideLiteAccess.Users)]
    [HttpGet("{id:long}", Name = GetPaymentRoute)]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentResponse>> GetById(
        [FromRoute] long id,
        [FromServices] IQueryHandler<GetPaymentByIdQuery, GetPaymentByIdResult> handler,
        CancellationToken cancellationToken)
    {
        if (await CheckPaymentAccessAsync(id, cancellationToken) is { } denied)
        {
            return denied;
        }

        var query = new GetPaymentByIdQuery(id);
        var result = await handler.HandleAsync(query, cancellationToken);

        var response = new PaymentResponse(
            result.Id,
            result.TripId,
            result.PaymentMethod,
            result.ProviderCode,
            result.ProviderTransactionId,
            result.GatewayToken,
            result.Amount,
            result.IdempotencyKey,
            result.Status,
            result.PaidAt,
            result.CreatedAt,
            result.UpdatedAt,
            result.InvoiceNumber,
            result.ProviderOrderId,
            result.ProviderTransactionRecordId
        );

        return Ok(response);
    }

    [Authorize(Roles = RideLiteAccess.Users + "," + RideLiteAccess.TripService)]
    [HttpGet]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentResponse>> GetByTripId(
        [FromQuery] long tripId,
        [FromServices] IQueryHandler<GetPaymentByTripIdQuery, GetPaymentByTripIdResult> handler,
        CancellationToken cancellationToken)
    {
        if (await CheckTripAccessAsync(tripId, cancellationToken) is { } denied)
        {
            return denied;
        }

        var query = new GetPaymentByTripIdQuery(tripId);
        var result = await handler.HandleAsync(query, cancellationToken);

        var response = new PaymentResponse(
            result.Id,
            result.TripId,
            result.PaymentMethod,
            result.ProviderCode,
            result.ProviderTransactionId,
            result.GatewayToken,
            result.Amount,
            result.IdempotencyKey,
            result.Status,
            result.PaidAt,
            result.CreatedAt,
            result.UpdatedAt,
            result.InvoiceNumber,
            result.ProviderOrderId,
            result.ProviderTransactionRecordId
        );

        return Ok(response);
    }

    [Authorize(Roles = RideLiteAccess.TripService)]
    [HttpGet("/internal/payment-checkouts/{tripId:long}")]
    public async Task<IActionResult> FindTripCheckout(
        long tripId, [FromQuery] string idempotencyKey, CancellationToken cancellationToken)
    {
        var payment = await paymentRepository.FindTripCheckoutAsync(tripId, idempotencyKey, cancellationToken);
        return payment is null ? NotFound() : Ok(new
        {
            payment.Id, payment.TripId, payment.PaymentMethod, payment.Amount, payment.Status
        });
    }

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpGet("{id:long}/trip-sync")]
    public async Task<ActionResult<RetrySnapshot>> GetTripSync(
        long id, [FromServices] TripPaymentSynchronization synchronization, CancellationToken cancellationToken)
    {
        var retry = await synchronization.GetStatusAsync(id, cancellationToken);
        return retry is null ? NotFound() : Ok(retry);
    }

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpPost("{id:long}/trip-sync/retry")]
    public async Task<IActionResult> RetryTripSync(
        long id, [FromServices] TripPaymentSynchronization synchronization, CancellationToken cancellationToken)
    {
        return await synchronization.RequeueAsync(id, cancellationToken) ? Accepted() : Conflict();
    }

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpPost("{id:long}/process")]
    [ProducesResponseType(typeof(ProcessPaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProcessPaymentResponse>> Process(
        [FromRoute] long id,
        [FromServices] ICommandHandler<ProcessPaymentCommand, ProcessPaymentResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new ProcessPaymentCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new ProcessPaymentResponse(
            result.PaymentId,
            result.Status,
            result.UpdatedAt
        );

        return Ok(response);
    }

    [Authorize(Roles = RideLiteAccess.Operator)]
    [HttpPost("{id:long}/complete")]
    [ProducesResponseType(typeof(CompletePaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompletePaymentResponse>> Complete(
        [FromRoute] long id,
        [FromBody] CompletePaymentRequest request,
        [FromServices] ICommandHandler<CompletePaymentCommand, CompletePaymentResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CompletePaymentCommand(
            id,
            request.ProviderTransactionId,
            request.GatewayToken
        );

        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new CompletePaymentResponse(
            result.PaymentId,
            result.Status,
            result.ProviderTransactionId,
            result.GatewayToken,
            result.PaidAt,
            result.UpdatedAt
        );

        return Ok(response);
    }

    [Authorize(Roles = RideLiteAccess.Users)]
    [HttpPost("{id:long}/cancel")]
    [ProducesResponseType(typeof(CancelPaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CancelPaymentResponse>> Cancel(
        [FromRoute] long id,
        [FromServices] ICommandHandler<CancelPaymentCommand, CancelPaymentResult> handler,
        CancellationToken cancellationToken)
    {
        if (await CheckPaymentAccessAsync(id, cancellationToken) is { } denied)
        {
            return denied;
        }

        var command = new CancelPaymentCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new CancelPaymentResponse(
            result.PaymentId,
            result.Status,
            result.UpdatedAt
        );

        return Ok(response);
    }

    private async Task<ActionResult?> CheckPaymentAccessAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (User.IsOperator())
        {
            return null;
        }

        var payment = await paymentRepository.GetByIdAsync(paymentId, cancellationToken);
        return payment is null ? NotFound() : await CheckTripAccessAsync(payment.TripId, cancellationToken);
    }

    private async Task<ActionResult?> CheckTripAccessAsync(long tripId, CancellationToken cancellationToken)
    {
        if (User.IsOperator() || User.IsInRole(RideLiteAccess.TripService))
        {
            return null;
        }

        if (User.RiderId() is null && User.DriverId() is null)
        {
            return Forbid();
        }

        try
        {
            using var client = clients.CreateClient("trip");
            using var response = await client.GetAsync($"trips/{tripId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return NotFound();
            }

            response.EnsureSuccessStatusCode();
            var trip = await response.Content.ReadFromJsonAsync<TripOwner>(cancellationToken);
            if (trip is null || trip.RiderId <= 0)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            return User.OwnsTrip(trip.RiderId, trip.DriverId) ? null : Forbid();
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    private sealed record TripOwner(long RiderId, long? DriverId);

}
