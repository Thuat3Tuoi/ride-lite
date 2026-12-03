using BuildingBlocks.SharedKernel.Pricing;
using MatchingPricing.Application.Abstractions.Pricing;

namespace MatchingPricing.Application.Features.Pricing.Factory;

public sealed class PricingStrategyFactory : IPricingStrategyFactory
{
    private readonly Dictionary<string, IPricingStrategy> _strategies;
    private readonly (string Method, DriverSupplyRule Rule)[] _rules;

    public PricingStrategyFactory(IEnumerable<IPricingStrategy> strategies, PricingOptions options)
    {
        _strategies = strategies.ToDictionary(strategy => strategy.PricingMethod, StringComparer.Ordinal);
        if (_strategies.Keys.Any(code => !PricingMethodCode.IsValid(code)))
        {
            throw new InvalidOperationException("A pricing strategy has an invalid method code.");
        }

        _rules = _strategies.Values
            .Select(strategy => (Method: strategy.PricingMethod, Rule: strategy.GetSupplyRule(options)))
            .OrderByDescending(entry => entry.Rule.Priority)
            .ThenBy(entry => entry.Method, StringComparer.Ordinal)
            .ToArray();
        NearbyDriverLimit = _rules.Max(entry => entry.Rule.LookupLimit);
    }

    public int NearbyDriverLimit { get; }
    public string SelectMethod(int nearbyDrivers) => _rules.First(entry => entry.Rule.Matches(nearbyDrivers)).Method;
    public bool Supports(string? pricingMethod) => pricingMethod is not null && _strategies.ContainsKey(pricingMethod);
    public IPricingStrategy GetPricingStrategy(string pricingMethod) => _strategies[pricingMethod];
}
