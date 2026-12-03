namespace Payment.Application.Features.Refund.Commands.ReconcileSePayV2Refund;

public sealed record ReconcileSePayV2RefundCommand(long RefundId, string? OperatorSubject);
