namespace Payment.Application.Features.Checkout;

public sealed class CheckoutOptions
{
    public string MerchantId { get; init; } = string.Empty;
    public string MerchantSecretKey { get; init; } = string.Empty;
    public string IpnSecretKey { get; init; } = string.Empty;
    public string PublicBaseUrl { get; init; } = string.Empty;

    public bool SePayEnabled => !string.IsNullOrWhiteSpace(MerchantId)
        && !string.IsNullOrWhiteSpace(MerchantSecretKey)
        && !string.IsNullOrWhiteSpace(IpnSecretKey)
        && Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "http"
        && uri.UserInfo.Length == 0
        && uri.PathAndQuery == "/"
        && uri.Fragment.Length == 0;

}
