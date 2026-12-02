namespace BuildingBlocks.SharedKernel.Retry;

public static class RetryBackoff
{
    public static TimeSpan GetDelay(TimeSpan initialDelay, TimeSpan maxDelay, int failedAttempt)
    {
        var upperBound = Math.Min(maxDelay.TotalMilliseconds,
            initialDelay.TotalMilliseconds * Math.Pow(2, failedAttempt - 1));
        return TimeSpan.FromMilliseconds(upperBound * (0.5 + Random.Shared.NextDouble() * 0.5));
    }
}
