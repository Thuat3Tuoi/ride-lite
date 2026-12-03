using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

using Payment.Application.Features.Checkout;
using Payment.Domain.Enumerators;

using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Presentation.Checkout;

internal static class SePayCheckoutForm
{
    private const string SandboxAction = "https://pay-sandbox.sepay.vn/v1/checkout/init";

    public static string Render(PaymentEntity payment, CheckoutOptions options, Uri returnUrl)
    {
        // SePay signs these fields in its prescribed order.
        List<KeyValuePair<string, string>> fields =
        [
            new("order_amount", payment.Amount.ToString("0", CultureInfo.InvariantCulture)),
            new("merchant", options.MerchantId),
            new("currency", "VND"),
            new("operation", "PURCHASE"),
            new("order_description", $"Thanh toan chuyen RideLite {payment.TripId}"),
            new("order_invoice_number", payment.InvoiceNumber!)
        ];
        if (PaymentMethodCodes.IsOnline(payment.PaymentMethod))
        {
            fields.Add(new("payment_method", payment.PaymentMethod));
        }

        fields.AddRange([
            new("success_url", returnUrl.AbsoluteUri),
            new("error_url", returnUrl.AbsoluteUri),
            new("cancel_url", returnUrl.AbsoluteUri)
        ]);

        var signedFields = string.Join(",", fields.Select(field => $"{field.Key}={field.Value}"));
        var signature = Convert.ToBase64String(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.MerchantSecretKey),
            Encoding.UTF8.GetBytes(signedFields)));

        var html = new StringBuilder($"""
            <!doctype html>
            <html lang="vi">
            <head><meta charset="utf-8"><title>Thanh toán RideLite</title></head>
            <body>
            <form method="post" action="{SandboxAction}">
            """);
        foreach (var field in fields)
        {
            AppendHiddenField(html, field.Key, field.Value);
        }

        AppendHiddenField(html, "signature", signature);
        html.Append("""
            <button type="submit">Mở SePay Sandbox</button>
            </form>
            <script>document.forms[0].submit()</script>
            </body>
            </html>
            """);
        return html.ToString();
    }

    public static string RenderQr(PaymentEntity payment, string qrUrl) => $"""
        <!doctype html>
        <html lang="vi">
        <head><meta charset="utf-8"><title>Thanh toán RideLite</title></head>
        <body>
        <h1>Quét QR để chuyển khoản</h1>
        <p>Số tiền {payment.Amount.ToString("0", CultureInfo.InvariantCulture)} VND</p>
        <p>Tài khoản ảo {HtmlEncoder.Default.Encode(payment.SePayVirtualAccount!)}</p>
        <img src="{HtmlEncoder.Default.Encode(qrUrl)}" alt="Mã QR chuyển khoản">
        <p>Quay lại RideLite để kiểm tra kết quả thanh toán.</p>
        </body>
        </html>
        """;

    private static void AppendHiddenField(StringBuilder html, string name, string value)
    {
        html.AppendLine($"""<input type="hidden" name="{name}" value="{HtmlEncoder.Default.Encode(value)}">""");
    }
}
