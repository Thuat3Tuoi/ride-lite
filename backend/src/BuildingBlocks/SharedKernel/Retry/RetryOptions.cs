namespace BuildingBlocks.SharedKernel.Retry;

public sealed class RetryOptions
{
    public const string SectionName = "PaymentRetry";

    public int MaxAttempts { get; init; } = 5;
    public int InitialDelaySeconds { get; init; } = 2;
    public int MaxDelaySeconds { get; init; } = 30;
    public int AttemptTimeoutSeconds { get; init; } = 25;
    public int PollIntervalSeconds { get; init; } = 2;

    public bool IsValid() => MaxAttempts is > 0 and <= 100
        && InitialDelaySeconds > 0 && MaxDelaySeconds >= InitialDelaySeconds
        && AttemptTimeoutSeconds is > 0 and <= 300 && PollIntervalSeconds > 0;
}
