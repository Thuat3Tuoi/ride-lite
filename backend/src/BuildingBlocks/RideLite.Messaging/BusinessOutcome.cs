using System.Diagnostics.Metrics;

namespace RideLite.Messaging;

public readonly record struct BusinessOutcome(Counter<long> Counter, string Outcome)
{
    internal void Record(long count = 1) => Counter.Add(count, new KeyValuePair<string, object?>("outcome", Outcome));
}
