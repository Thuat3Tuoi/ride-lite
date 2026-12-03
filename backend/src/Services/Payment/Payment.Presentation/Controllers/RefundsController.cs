using Payment.Domain.Enumerators;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RideLite.Security.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Refund.Commands.CompleteRefund;
using Payment.Application.Features.Refund.Commands.ConfirmSePayVoid;
using Payment.Application.Features.Refund.Commands.ConfirmSettlementReceipt;
using Payment.Application.Features.Refund.Commands.CreateRefund;
using Payment.Application.Features.Refund.Commands.ProcessRefund;
using Payment.Application.Features.Refund.Commands.ReconcileSePayV2Refund;
using Payment.Application.Features.Refund.Queries.GetRefundById;
using Payment.Application.Features.Refund.Queries.GetRefundsByPaymentId;
using Payment.Presentation.Contracts.Requests;
using Payment.Presentation.Contracts.Responses;

namespace Payment.Presentation.Controllers;

[Authorize(Roles = RideLiteAccess.Operator)]
[ApiController]
[Route("refunds")]
public sealed class RefundsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(CreateRefundResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateRefundResponse>> Create(
        [FromBody] CreateRefundRequest request,
        [FromServices] ICommandHandler<CreateRefundCommand, CreateRefundResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CreateRefundCommand(
            request.PaymentId,
            request.Amount,
            request.IdempotencyKey,
            request.Reason
        );

        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new CreateRefundResponse(
            result.Id,
            result.PaymentId,
            result.Amount,
            result.Status,
            result.IdempotencyKey,
            result.Reason,
            result.CreatedAt
        );

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(RefundResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RefundResponse>> GetById(
        [FromRoute] long id,
        [FromServices] IQueryHandler<GetRefundByIdQuery, GetRefundByIdResult> handler,
        CancellationToken cancellationToken)
    {
        var query = new GetRefundByIdQuery(id);
        var result = await handler.HandleAsync(query, cancellationToken);

        var response = new RefundResponse(
            result.Id,
            result.PaymentId,
            result.ProviderRefundId,
            result.Amount,
            result.Reason,
            result.Status,
            result.IdempotencyKey,
            result.RefundedAt,
            result.CreatedAt,
            result.UpdatedAt,
            result.ConfirmationSource,
            result.ConfirmedBy,
            result.ProviderConfirmationStatus
        );

        return Ok(response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RefundResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RefundResponse>>> GetByPaymentId(
        [FromQuery] long paymentId,
        [FromServices] IQueryHandler<GetRefundsByPaymentIdQuery, GetRefundsByPaymentIdResult> handler,
        CancellationToken cancellationToken)
    {
        var query = new GetRefundsByPaymentIdQuery(paymentId);
        var result = await handler.HandleAsync(query, cancellationToken);

        var response = result.Refunds
            .Select(r => new RefundResponse(
                r.Id,
                r.PaymentId,
                r.ProviderRefundId,
                r.Amount,
                r.Reason,
                r.Status,
                r.IdempotencyKey,
                r.RefundedAt,
                r.CreatedAt,
                ConfirmationSource: r.ConfirmationSource,
                ConfirmedBy: r.ConfirmedBy,
                ProviderConfirmationStatus: r.ProviderConfirmationStatus))
            .ToList();

        return Ok(response);
    }

    [HttpPost("{id:long}/process")]
    [ProducesResponseType(typeof(ProcessRefundResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProcessRefundResponse>> Process(
        [FromRoute] long id,
        [FromServices] ICommandHandler<ProcessRefundCommand, ProcessRefundResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new ProcessRefundCommand(id);
        var result = await handler.HandleAsync(command, cancellationToken);

        var response = new ProcessRefundResponse(
            result.RefundId,
            result.Status,
            result.UpdatedAt
        );

        return Ok(response);
    }

    [HttpPost("{id:long}/complete")]
    [ProducesResponseType(typeof(CompleteRefundResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompleteRefundResponse>> Complete(
        [FromRoute] long id,
        [FromBody] CompleteRefundRequest request,
        [FromServices] ICommandHandler<CompleteRefundCommand, CompleteRefundResult> handler,
        CancellationToken cancellationToken)
    {
        var command = new CompleteRefundCommand(id, request.ProviderRefundId, User.FindFirstValue("sub"));
        var result = await handler.HandleAsync(command, cancellationToken);
        return Ok(ToCompletionResponse(result));
    }

    [HttpPost("{id:long:min(1)}/confirm-sepay-void")]
    [ProducesResponseType(typeof(CompleteRefundResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CompleteRefundResponse>> ConfirmSePayVoid(
        long id,
        [FromServices] ICommandHandler<ConfirmSePayVoidCommand, CompleteRefundResult> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ConfirmSePayVoidCommand(id, User.FindFirstValue("sub")), cancellationToken);
        return Ok(ToCompletionResponse(result));
    }

    [HttpPost("{id:long:min(1)}/confirm-settlement-receipt")]
    [ProducesResponseType(typeof(CompleteRefundResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompleteRefundResponse>> ConfirmSettlementReceipt(
        long id, [FromBody] ConfirmSettlementReceiptRequest request,
        [FromServices] ICommandHandler<ConfirmSettlementReceiptCommand, CompleteRefundResult> handler,
        CancellationToken cancellationToken)
    {
        if (User.FindFirstValue("sub") is not { Length: > 0 } subject)
        {
            return Forbid();
        }
        var result = await handler.HandleAsync(new ConfirmSettlementReceiptCommand(id, request.InvoiceNumber,
            request.Amount, request.Currency, request.ReceiptReference, subject), cancellationToken);
        return Ok(ToCompletionResponse(result));
    }

    [HttpPost("{id:long:min(1)}/reconcile-sepay-v2")]
    public async Task<ActionResult<CompleteRefundResponse>> ReconcileSePayV2(
        long id, [FromServices] ICommandHandler<ReconcileSePayV2RefundCommand, CompleteRefundResult> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ReconcileSePayV2RefundCommand(id, User.FindFirstValue("sub")), cancellationToken);
        var response = ToCompletionResponse(result);
        return result.Status == nameof(RefundStatus.Processing) ? Accepted(response) : Ok(response);
    }

    private static CompleteRefundResponse ToCompletionResponse(CompleteRefundResult result) => new(
        result.RefundId, result.Status, result.ProviderRefundId, result.RefundedAt, result.UpdatedAt,
        result.ConfirmationSource, result.ConfirmedBy, result.ProviderConfirmationStatus);
}
