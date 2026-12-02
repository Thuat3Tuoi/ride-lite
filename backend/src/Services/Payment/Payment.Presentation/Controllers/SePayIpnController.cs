using Microsoft.AspNetCore.Authorization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Payment.Application.Features.Checkout;

namespace Payment.Presentation.Controllers;

[AllowAnonymous]
[ApiController]
[Route("payment-notifications/sepay")]
public sealed class SePayIpnController(CheckoutOptions options, CheckoutSettlement settlement) : ControllerBase
{
    private static readonly JsonSerializerOptions IpnJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.IpnSecretKey))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var key = Request.Headers["X-Secret-Key"];
        if (key.Count != 1 || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(key.ToString()), Encoding.UTF8.GetBytes(options.IpnSecretKey)))
        {
            return Unauthorized();
        }

        IpnNotification? notification;
        try
        {
            notification = await Request.ReadFromJsonAsync<IpnNotification>(IpnJsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return BadRequest();
        }
        catch (BadHttpRequestException exception)
        {
            return StatusCode(exception.StatusCode);
        }

        if (notification?.NotificationType == "TRANSACTION_VOID")
        {
            return Ok(new { success = true });
        }

        var order = notification?.Order;
        var transaction = notification?.Transaction;
        var providerOrderId = NormalizeReference(order?.OrderId);
        var transactionRecordId = NormalizeReference(transaction?.Id);
        var receipt = NormalizeReference(transaction?.TransactionId) ?? transactionRecordId;
        if (notification?.NotificationType != "ORDER_PAID"
            || order?.OrderStatus != "CAPTURED"
            || transaction?.TransactionStatus != "APPROVED"
            || transaction.TransactionType != "PAYMENT"
            || order.OrderCurrency != "VND" || transaction.TransactionCurrency != "VND"
            || order.OrderAmount <= 0 || transaction.TransactionAmount <= 0
            || string.IsNullOrWhiteSpace(order.OrderInvoiceNumber) || order.OrderInvoiceNumber.Length > 36
            || receipt is null || receipt.Length > 128
            || providerOrderId?.Length > 128 || transactionRecordId?.Length > 128)
        {
            return BadRequest();
        }

        await settlement.ConfirmSePayAsync(
            order.OrderInvoiceNumber, receipt, transaction.PaymentMethod,
            order.OrderAmount, transaction.TransactionAmount, providerOrderId, transactionRecordId, cancellationToken);

        return Ok(new { success = true });
    }

    private static string? NormalizeReference(string? reference) =>
        string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();

    private sealed record IpnNotification(string? NotificationType, IpnOrder? Order, IpnTransaction? Transaction);

    private sealed record IpnOrder(
        string? OrderStatus, string? OrderCurrency, decimal OrderAmount, string? OrderInvoiceNumber, string? OrderId);

    private sealed record IpnTransaction(
        string? TransactionId, string? TransactionType, string? TransactionStatus, string? PaymentMethod,
        string? TransactionCurrency, decimal TransactionAmount, string? Id);
}
