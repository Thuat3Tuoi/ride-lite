namespace Payment.Presentation.Contracts.Requests;

public sealed record ConfirmSettlementReceiptRequest(
    string InvoiceNumber, decimal Amount, string Currency, string ReceiptReference);
