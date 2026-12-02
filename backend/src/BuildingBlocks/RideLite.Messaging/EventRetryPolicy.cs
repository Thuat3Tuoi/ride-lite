using System.Data.Common;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;

namespace RideLite.Messaging;

internal static class EventRetryPolicy
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(25);

    public static TimeSpan GetDelay(int failedAttempt) =>
        RetryBackoff.GetDelay(TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2), failedAttempt);

    public static bool IsTransient(Exception exception, bool attemptTimedOut) => exception switch
    {
        DbUpdateConcurrencyException => true,
        DbException databaseError => databaseError.IsTransient,
        AppException applicationError => applicationError.Error.IsTransient,
        TimeoutException => true,
        OperationCanceledException => attemptTimedOut,
        DbUpdateException or InvalidOperationException when exception.InnerException is { } inner =>
            IsTransient(inner, attemptTimedOut),
        _ => false
    };
}
