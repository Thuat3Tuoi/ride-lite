using RefundEntity = Payment.Domain.Entities.Refund;

namespace Payment.Application.Features.Refund.Commands.CompleteRefund;

public sealed record CompleteRefundResult(
    long RefundId,
    string Status,
    string ProviderRefundId,
    DateTimeOffset? RefundedAt,
    DateTimeOffset UpdatedAt,
    string? ConfirmationSource,
    string? ConfirmedBy,
    string? ProviderConfirmationStatus)
{
    public static CompleteRefundResult FromRefund(RefundEntity refund) => new(
        refund.Id, refund.Status.ToString(), refund.ProviderRefundId!, refund.RefundedAt, refund.UpdatedAt,
        refund.ConfirmationSource?.ToString(), refund.ConfirmedBy, refund.ProviderConfirmationStatus);
}

