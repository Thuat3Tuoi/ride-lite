namespace BuildingBlocks.SharedKernel.Pricing;

public static class PricingMethodCode
{
    public const int MaxLength = 32;

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= MaxLength && value == value.Trim()
        && !value.Any(char.IsControl);
}
