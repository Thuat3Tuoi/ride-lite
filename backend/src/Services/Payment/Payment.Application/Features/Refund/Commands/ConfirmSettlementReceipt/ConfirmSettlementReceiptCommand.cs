namespace Payment.Application.Features.Refund.Commands.ConfirmSettlementReceipt;

public sealed record ConfirmSettlementReceiptCommand(
    long RefundId, string InvoiceNumber, decimal Amount, string Currency, string ReceiptReference, string OperatorSubject);
