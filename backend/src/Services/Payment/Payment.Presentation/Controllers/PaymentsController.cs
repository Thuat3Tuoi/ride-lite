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
public sealed class PaymentsController : ControllerBase
{
    private const string GetPaymentRoute = "get-payment";

    [HttpPost]
    [ProducesResponseType(typeof(CreatePaymentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreatePaymentResponse>> Create(
        [FromBody] CreatePaymentRequest request,
        [FromServices] ICommandHandler<CreatePaymentCommand, CreatePaymentResult> handler,
        CancellationToken cancellationToken)
    {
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

    [HttpGet("{id:long}/checkout")]
    public async Task<IActionResult> Checkout(
        long id,
        [FromServices] IPaymentRepository payments,
        [FromServices] CheckoutOptions options,
        [FromServices] LinkGenerator links,
        CancellationToken cancellationToken)
    {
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

        var returnPath = links.GetPathByRouteValues(HttpContext, GetPaymentRoute, new { id }, pathBase: "/api")
            ?? throw new InvalidOperationException("Payment status URL could not be generated.");
        var returnUrl = new Uri(new Uri(options.PublicBaseUrl), returnPath);
        Response.Headers.CacheControl = "no-store";
        return Content(SePayCheckoutForm.Render(payment, options, returnUrl), "text/html; charset=utf-8");
    }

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

    [HttpGet("{id:long}", Name = GetPaymentRoute)]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentResponse>> GetById(
        [FromRoute] long id,
        [FromServices] IQueryHandler<GetPaymentByIdQuery, GetPaymentByIdResult> handler,
        CancellationToken cancellationToken)
    {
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
            result.UpdatedAt
        );

        return Ok(response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentResponse>> GetByTripId(
        [FromQuery] long tripId,
        [FromServices] IQueryHandler<GetPaymentByTripIdQuery, GetPaymentByTripIdResult> handler,
        CancellationToken cancellationToken)
    {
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
            result.UpdatedAt
        );

        return Ok(response);
    }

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
        var command = new CancelPaymentCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new CancelPaymentResponse(
            result.PaymentId,
            result.Status,
            result.UpdatedAt
        );

        return Ok(response);
    }
}
