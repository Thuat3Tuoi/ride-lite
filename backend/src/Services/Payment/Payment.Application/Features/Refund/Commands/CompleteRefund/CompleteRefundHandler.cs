using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Refund.Commands.CompleteRefund;

public sealed class CompleteRefundHandler : ICommandHandler<CompleteRefundCommand, CompleteRefundResult>
{
    private readonly IRefundRepository _refundRepository;

    public CompleteRefundHandler(IRefundRepository refundRepository)
    {
        _refundRepository = refundRepository;
    }

    public async Task<CompleteRefundResult> HandleAsync(
        CompleteRefundCommand command,
        CancellationToken cancellationToken = default)
    {
        var refund = await _refundRepository.GetByIdAsync(
            command.RefundId,
            cancellationToken
        );

        if (refund is null)
        {
            throw new AppException(PaymentErrors.RefundNotFound);
        }

        if (refund.Status == RefundStatus.Processing)
        {
            refund.MarkSucceeded(command.ProviderRefundId);
            await _refundRepository.SaveSettlementAsync(refund, cancellationToken);
        }
        else if (refund.Status != RefundStatus.Succeeded
            || refund.ProviderRefundId != command.ProviderRefundId.Trim())
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        return new CompleteRefundResult(
            refund.Id,
            refund.Status.ToString(),
            refund.ProviderRefundId!,
            refund.RefundedAt,
            refund.UpdatedAt
        );
    }
}
