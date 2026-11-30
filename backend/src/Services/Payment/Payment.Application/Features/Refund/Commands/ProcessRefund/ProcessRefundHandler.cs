using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Refund.Commands.ProcessRefund;

public sealed class ProcessRefundHandler : ICommandHandler<ProcessRefundCommand, ProcessRefundResult>
{
    private readonly IRefundRepository _refundRepository;

    public ProcessRefundHandler(IRefundRepository refundRepository)
    {
        _refundRepository = refundRepository;
    }

    public async Task<ProcessRefundResult> HandleAsync(
        ProcessRefundCommand command,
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

        if (refund.Status != RefundStatus.Pending)
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        refund.MarkProcessing();

        await _refundRepository.SaveChangesAsync(cancellationToken);

        return new ProcessRefundResult(
            refund.Id,
            refund.Status.ToString(),
            refund.UpdatedAt
        );
    }
}
