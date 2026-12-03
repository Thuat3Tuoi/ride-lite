using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Checkout.SePayV2;

namespace Payment.Presentation.Controllers;

[AllowAnonymous]
[ApiController]
[Route("payment-notifications/sepay-v2")]
public sealed class SePayV2WebhookController(CheckoutOptions options, SePayV2Checkout checkout, TimeProvider clock)
    : ControllerBase
{
    private const int MaxSize = 16 * 1024;

    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(MaxSize)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (!options.SePayV2Enabled)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var timestamps = Request.Headers["X-SePay-Timestamp"];
        var signatures = Request.Headers["X-SePay-Signature"];
        var signature = signatures.ToString();
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (timestamps.Count != 1 || signatures.Count != 1
            || !long.TryParse(timestamps[0], NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            || timestamp < now - 300 || timestamp > now + 300
            || signature.Length != 71 || !signature.StartsWith("sha256=", StringComparison.Ordinal))
        {
            return Unauthorized();
        }

        var body = new byte[MaxSize + 1];
        var read = await Request.Body.ReadAtLeastAsync(body, body.Length, false, cancellationToken);
        if (read > MaxSize)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        using var hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.V2WebhookSecret));
        hash.AppendData(Encoding.UTF8.GetBytes(timestamps[0] + "."));
        hash.AppendData(body.AsSpan(0, read));
        var expected = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(signature[7..]), Encoding.ASCII.GetBytes(expected)))
        {
            return Unauthorized();
        }

        IncomingTransfer? notification;
        try
        {
            notification = JsonSerializer.Deserialize<IncomingTransfer>(body.AsSpan(0, read), JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        if (notification?.TransferType is not ("in" or "out"))
        {
            return BadRequest();
        }

        if (notification is { TransferType: "in", SubAccount: { Length: > 0 and <= 64 } va })
        {
            if (notification.TransferAmount <= 0 || string.IsNullOrWhiteSpace(notification.ReferenceCode)
                || notification.ReferenceCode.Length > 128)
            {
                return BadRequest();
            }

            await checkout.ConfirmIncomingAsync(options.V2BankAccountId, va, notification.ReferenceCode,
                notification.TransferAmount, cancellationToken);
        }

        return Ok(new { success = true });
    }

    private sealed record IncomingTransfer(string? TransferType, string? SubAccount, string? ReferenceCode, decimal TransferAmount);
}
