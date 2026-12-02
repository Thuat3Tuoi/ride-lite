using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Checkout;

public sealed class PaymentMethodFactory(CheckoutOptions options)
{
    private static readonly (string Code, Func<IPaymentMethod> Create)[] Methods =
    [
        (PaymentMethodCodes.Cash, static () => new CashPaymentMethod()),
        (PaymentMethodCodes.BankTransfer,
            static () => new SePayPaymentMethod(PaymentMethodCodes.BankTransfer, "QR ngân hàng")),
        (PaymentMethodCodes.Card,
            static () => new SePayPaymentMethod(PaymentMethodCodes.Card, "Thẻ quốc tế")),
        (PaymentMethodCodes.NapasBankTransfer,
            static () => new SePayPaymentMethod(PaymentMethodCodes.NapasBankTransfer, "QR NAPAS"))
    ];

    public static bool IsSupported(string? code) => FindCreator(code) is not null;

    public IEnumerable<IPaymentMethod> GetAvailable() =>
        Methods.Select(method => method.Create()).Where(method => method.IsAvailable(options));

    public IPaymentMethod Create(string? code)
    {
        var create = FindCreator(code) ?? throw new AppException(PaymentErrors.PaymentMethodUnsupported);
        var method = create();
        if (!method.IsAvailable(options))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        return method;
    }

    private static Func<IPaymentMethod>? FindCreator(string? code)
    {
        var normalizedCode = code?.Trim().ToUpperInvariant();
        return Methods.FirstOrDefault(method => method.Code == normalizedCode).Create;
    }
}
