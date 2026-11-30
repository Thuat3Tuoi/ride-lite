namespace Payment.Domain.Enumerators;

public static class PaymentMethodCodes
{
    public const string Cash = "CASH";
    public const string BankTransfer = "BANK_TRANSFER";
    public const string Card = "CARD";
    public const string NapasBankTransfer = "NAPAS_BANK_TRANSFER";
    public const string SePayProvider = "SEPAY";

    public static bool IsOnline(string? code) => code is BankTransfer or Card or NapasBankTransfer;

    public static bool IsSupported(string? code) => code == Cash || IsOnline(code);
}
