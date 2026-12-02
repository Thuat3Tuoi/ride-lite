using Microsoft.AspNetCore.Authorization;
using RideLite.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payment.Application.Features.Checkout;
using Payment.Presentation.Contracts.Responses;

namespace Payment.Presentation.Controllers;

[Authorize(Roles = RideLiteAccess.Users + "," + RideLiteAccess.TripService)]
[ApiController]
[Route("payment-methods")]
public sealed class PaymentMethodsController(PaymentMethodFactory paymentMethods) : ControllerBase
{
    [HttpGet]
    public IEnumerable<PaymentMethodResponse> GetAvailable() =>
        paymentMethods.GetAvailable().Select(method => new PaymentMethodResponse(method.Code, method.Name));
}
