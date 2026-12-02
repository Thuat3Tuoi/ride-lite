namespace BuildingBlocks.SharedKernel.Retry;

public enum RetryStatus
{
    Pending,
    Running,
    Succeeded,
    Rejected,
    Exhausted
}

public enum RetryResult
{
    Succeeded,
    TransientFailure,
    TimedOut,
    Interrupted,
    Rejected
}

public abstract class RetryJob
{
    public int Attempts { get; private set; }
    public RetryStatus Status { get; private set; } = RetryStatus.Pending;
    public DateTime? NextAttemptAt { get; protected set; } = DateTime.UnixEpoch;
    public RetryResult? LastResult { get; private set; }
    public int? LastErrorCode { get; private set; }
    public Guid Version { get; private set; } = Guid.NewGuid();

    public bool IsDue(DateTime now) => NextAttemptAt <= now
        && Status is RetryStatus.Pending or RetryStatus.Running;

    internal bool Claim(DateTime now, RetryOptions options)
    {
        if (Status == RetryStatus.Running)
        {
            LastResult = RetryResult.Interrupted;
            LastErrorCode = null;
        }

        Version = Guid.NewGuid();
        if (Attempts >= options.MaxAttempts)
        {
            Status = RetryStatus.Exhausted;
            NextAttemptAt = null;
            return false;
        }

        Attempts++;
        Status = RetryStatus.Running;
        // Allow the call and database write to finish before another worker can reclaim it.
        NextAttemptAt = now.AddSeconds(options.AttemptTimeoutSeconds * 2);
        return true;
    }

    internal void Finish(RetryResult result, int? errorCode, DateTime now, RetryOptions options)
    {
        LastResult = result;
        LastErrorCode = errorCode;
        Version = Guid.NewGuid();
        NextAttemptAt = null;

        Status = result switch
        {
            RetryResult.Succeeded => RetryStatus.Succeeded,
            RetryResult.Rejected => RetryStatus.Rejected,
            _ when Attempts >= options.MaxAttempts => RetryStatus.Exhausted,
            _ => RetryStatus.Pending
        };

        if (Status == RetryStatus.Pending)
        {
            var ceiling = Math.Min(options.MaxDelaySeconds, options.InitialDelaySeconds * Math.Pow(2, Attempts - 1));
            var delay = ceiling * (0.5 + Random.Shared.NextDouble() * 0.5);
            NextAttemptAt = now.AddSeconds(delay);
        }
    }

    protected void RecordExternalOutcome(RetryStatus status, RetryResult result, int? errorCode = null)
    {
        Attempts++;
        Status = status;
        LastResult = result;
        LastErrorCode = errorCode;
        NextAttemptAt = null;
        Version = Guid.NewGuid();
    }

    public void Restart(bool clearLastResult = false)
    {
        Attempts = 0;
        Status = RetryStatus.Pending;
        NextAttemptAt = DateTime.UnixEpoch;
        Version = Guid.NewGuid();
        if (clearLastResult)
        {
            LastResult = null;
            LastErrorCode = null;
        }
    }

    public RetrySnapshot Snapshot() =>
        new(Status, Attempts, NextAttemptAt, LastResult, LastErrorCode);
}

public sealed record RetrySnapshot(
    RetryStatus Status, int Attempts, DateTime? NextAttemptAt, RetryResult? LastResult, int? LastErrorCode);
