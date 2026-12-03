namespace MatchingPricing.Application.Features.Pricing;

public sealed record DriverSupplyRule(int Minimum, int? Maximum = null, int Priority = 0)
{
    public bool Matches(int count) => count >= Minimum && (Maximum is null || count <= Maximum);

    // Beyond this count, fetching another driver cannot change this rule's result.
    public int LookupLimit => Maximum is >= 0 and < int.MaxValue ? Maximum.Value + 1 : Minimum;
}
