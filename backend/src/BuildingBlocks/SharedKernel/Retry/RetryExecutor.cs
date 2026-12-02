using BuildingBlocks.SharedKernel.Errors;
using BuildingBlocks.SharedKernel.Exceptions;

namespace BuildingBlocks.SharedKernel.Retry;

public sealed class RetryExecutor(RetryOptions options, TimeProvider clock)
{
    public async Task<bool> TryRunAsync(
        RetryJob job,
        Func<CancellationToken, Task<bool>> save,
        Func<CancellationToken, Task> operation,
        ErrorCode temporaryError,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (!job.IsDue(now))
        {
            return false;
        }

        var claimed = job.Claim(now, options);
        if (!await save(cancellationToken) || !claimed)
        {
            return false;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.AttemptTimeoutSeconds), clock);
        using var call = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        var result = RetryResult.Succeeded;
        int? errorCode = null;
        try
        {
            await operation(call.Token);
        }
        catch (AppException exception)
        {
            errorCode = exception.Error.Code;
            result = exception.Error == temporaryError ? RetryResult.TransientFailure : RetryResult.Rejected;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            result = RetryResult.TimedOut;
            errorCode = temporaryError.Code;
        }

        job.Finish(result, errorCode, clock.GetUtcNow().UtcDateTime, options);
        return await save(cancellationToken);
    }
}
