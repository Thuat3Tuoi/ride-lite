using Microsoft.AspNetCore.Authorization;
using RideLite.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payment.Application.Features.Checkout;
using Payment.Domain.Enumerators;
using Payment.Presentation.Contracts.Responses;

namespace Payment.Presentation.Controllers;

[Authorize(Roles = RideLiteAccess.Users + "," + RideLiteAccess.TripService)]
[ApiController]
[Route("payment-methods")]
public sealed class PaymentMethodsController(CheckoutOptions checkoutOptions) : ControllerBase
{
    private static readonly IReadOnlyList<PaymentMethodResponse> Methods =
    [
        new(PaymentMethodCodes.Cash, "Tiền mặt"),
        new(PaymentMethodCodes.BankTransfer, "QR ngân hàng"),
        new(PaymentMethodCodes.Card, "Thẻ quốc tế"),
        new(PaymentMethodCodes.NapasBankTransfer, "QR NAPAS")
    ];

    [HttpGet]
    public IEnumerable<PaymentMethodResponse> GetAvailable() =>
        Methods.Where(method => checkoutOptions.SePayEnabled || method.Code == PaymentMethodCodes.Cash);
}
