using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Errors;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace RideLite.Messaging.Tests;

public sealed class EventRetryPolicyTests
{
    [Fact]
    public void RetryPolicy_RejectsInvalidMessagesAndBusinessFailures()
    {
        Assert.False(EventRetryPolicy.IsTransient(new JsonException(), attemptTimedOut: false));
        Assert.False(EventRetryPolicy.IsTransient(new InvalidOperationException(), attemptTimedOut: false));
        var validationError = new ErrorCode(1, "Invalid payment amount.", ErrorType.Validation);
        Assert.False(EventRetryPolicy.IsTransient(new AppException(validationError), attemptTimedOut: false));
        var genericFailure = new ErrorCode(2, "Unhandled internal error.", ErrorType.Internal);
        Assert.False(EventRetryPolicy.IsTransient(new AppException(genericFailure), attemptTimedOut: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RetryPolicy_UsesDatabaseProviderClassificationThroughEfWrapper(bool isTransient)
    {
        var exception = new InvalidOperationException("Provider failure",
            new DbUpdateException("Write failed", new DatabaseError(isTransient)));

        Assert.Equal(isTransient, EventRetryPolicy.IsTransient(exception, attemptTimedOut: false));
    }

    [Fact]
    public void RetryPolicy_RetriesKnownConcurrencyConflicts()
    {
        Assert.True(EventRetryPolicy.IsTransient(new DbUpdateConcurrencyException(), attemptTimedOut: false));
        var concurrencyError = new ErrorCode(3, "Concurrent trip update.", ErrorType.Conflict) { IsTransient = true };
        Assert.True(EventRetryPolicy.IsTransient(new AppException(concurrencyError), attemptTimedOut: false));
    }

    [Fact]
    public void RetryPolicy_RetriesTimeoutAndDistinguishesUnexpectedCancellation()
    {
        Assert.True(EventRetryPolicy.IsTransient(new TimeoutException(), attemptTimedOut: false));
        Assert.True(EventRetryPolicy.IsTransient(new OperationCanceledException(), attemptTimedOut: true));
        Assert.False(EventRetryPolicy.IsTransient(new OperationCanceledException(), attemptTimedOut: false));
    }

    [Theory]
    [InlineData(1, 125, 250)]
    [InlineData(2, 250, 500)]
    [InlineData(3, 500, 1000)]
    [InlineData(8, 1000, 2000)]
    public void Backoff_UsesJitterWithinExponentialBounds(int failedAttempt, int lowerMs, int upperMs)
    {
        var delay = EventRetryPolicy.GetDelay(failedAttempt);
        Assert.InRange(delay.TotalMilliseconds, lowerMs, upperMs);
    }

    [Fact]
    public void Backoff_VariesDelayAcrossRetriesAtTheSameAttempt()
    {
        var delays = Enumerable.Range(0, 16).Select(_ => EventRetryPolicy.GetDelay(1)).Distinct();

        Assert.True(delays.Count() > 1);
    }

    private sealed class DatabaseError(bool isTransient) : DbException
    {
        public override bool IsTransient => isTransient;
    }
}
