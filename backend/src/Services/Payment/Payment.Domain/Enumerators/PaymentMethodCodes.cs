namespace Payment.Domain.Enumerators;

public static class PaymentMethodCodes
{
    public const string Cash = "CASH";
    public const string BankTransfer = "BANK_TRANSFER";
    public const string Card = "CARD";
    public const string NapasBankTransfer = "NAPAS_BANK_TRANSFER";
    public const string SePayProvider = "SEPAY";

    public const string SePayV2Provider = "SEPAY_V2";

    public static bool IsOnline(string? code) => code is BankTransfer or Card or NapasBankTransfer;

    public static bool IsSupported(string? code) => code == Cash || IsOnline(code);
}
