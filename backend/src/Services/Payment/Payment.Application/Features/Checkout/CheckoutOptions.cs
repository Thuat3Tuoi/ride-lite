namespace Payment.Application.Features.Checkout;

public sealed class CheckoutOptions
{
    public string MerchantId { get; init; } = string.Empty;
    public string MerchantSecretKey { get; init; } = string.Empty;
    public string IpnSecretKey { get; init; } = string.Empty;
    public string PublicBaseUrl { get; init; } = string.Empty;

    public string V2ApiToken { get; init; } = string.Empty;
    public Guid V2BankAccountId { get; init; }
    public string V2WebhookSecret { get; init; } = string.Empty;
    public string? V2TerminalId { get; init; }
    public string? V2VaPrefix { get; init; }

    public bool SePayV2Enabled => V2BankAccountId != Guid.Empty
        && !string.IsNullOrWhiteSpace(V2ApiToken) && !string.IsNullOrWhiteSpace(V2WebhookSecret);

    public bool SePayEnabled => !string.IsNullOrWhiteSpace(MerchantId)
        && !string.IsNullOrWhiteSpace(MerchantSecretKey)
        && !string.IsNullOrWhiteSpace(IpnSecretKey)
        && Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http"
        && uri.UserInfo.Length == 0
        && uri.PathAndQuery == "/"
        && uri.Fragment.Length == 0;

}
