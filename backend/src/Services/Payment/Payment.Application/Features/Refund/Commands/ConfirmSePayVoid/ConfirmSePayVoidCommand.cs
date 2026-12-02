namespace Payment.Application.Features.Refund.Commands.ConfirmSePayVoid;

public sealed record ConfirmSePayVoidCommand(long RefundId, string? OperatorSubject);
