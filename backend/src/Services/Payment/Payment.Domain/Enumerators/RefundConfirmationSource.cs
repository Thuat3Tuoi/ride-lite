namespace Payment.Domain.Enumerators;

public enum RefundConfirmationSource
{
    OperatorCashReceipt,
    SePayCardVoid,
    OperatorSettlementReceipt,
    SePayBankRefund
}
