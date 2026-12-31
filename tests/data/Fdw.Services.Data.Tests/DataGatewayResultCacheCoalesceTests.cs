using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// Concurrent reads of one cache key are one read (FDW-983): the call that leads reads, the others wait for it.
/// What is asserted is how many times the read ran and what every caller was handed.
/// </summary>
public sealed class DataGatewayResultCacheCoalesceTests
{
    private const string Key = "partition|_cfg|conn.Connection:f=0000abcd:System.String";

    private static DataGatewayResultCache Cache()
        => new(new MemoryCache(new MemoryCacheOptions()), NullLoggerFactory.Instance);

    // A cache that reports each call that joins a read in flight.
    private static DataGatewayResultCache Cache(Action joined)
        => new(new MemoryCache(new MemoryCacheOptions()), new JoinHookLoggerFactory(joined));

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ConcurrentCallsForOneKeyRunTheReadOnceAndAllGetItsResult()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;

        async Task<Result<string>> Read()
        {
            Interlocked.Increment(ref runs);
            await release.Task;
            return Result<string>.Succeeded("one read");
        }

        var calls = Enumerable.Range(0, 10)
            .Select(_ => cache.Coalesce(Key, Read, TestContext.Current.CancellationToken))
            .ToArray();
        release.SetResult();
        var results = await Task.WhenAll(calls);

        runs.ShouldBe(1);
        results.Select(result => result.ShouldHaveSucceeded()).ShouldAllBe(value => value == "one read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task SequentialCallsEachRunTheReadBecauseNothingIsKeptOnceItIsDone()
    {
        var cache = Cache();
        var runs = 0;

        Task<Result<string>> Read()
        {
            Interlocked.Increment(ref runs);
            return Task.FromResult(Result<string>.Succeeded("read"));
        }

        await cache.Coalesce(Key, Read, TestContext.Current.CancellationToken);
        await cache.Coalesce(Key, Read, TestContext.Current.CancellationToken);

        runs.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task DifferentKeysAreDifferentReads()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;

        async Task<Result<string>> Read()
        {
            Interlocked.Increment(ref runs);
            await release.Task;
            return Result<string>.Succeeded("read");
        }

        var first = cache.Coalesce(Key, Read, TestContext.Current.CancellationToken);
        var second = cache.Coalesce(Key + "-other-partition", Read, TestContext.Current.CancellationToken);
        release.SetResult();
        await Task.WhenAll(first, second);

        runs.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task AFailureIsSharedWithTheCallersWaitingOnItButTheReadStillRanOnce()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;

        async Task<Result<string>> Read()
        {
            Interlocked.Increment(ref runs);
            await release.Task;
            return Failure.From(new Fdw.Messages.GenericMessage("the database refused"));
        }

        var calls = Enumerable.Range(0, 4)
            .Select(_ => cache.Coalesce(Key, Read, TestContext.Current.CancellationToken))
            .ToArray();
        release.SetResult();
        var results = await Task.WhenAll(calls);

        runs.ShouldBe(1);
        results.ShouldAllBe(result => result.IsFailure);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACancelledLeaderDoesNotFailAWaiterThatWasNotCancelled()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leaderToken = new CancellationTokenSource();

        async Task<Result<string>> LeaderRead()
        {
            await release.Task;
            leaderToken.Token.ThrowIfCancellationRequested();
            return Result<string>.Succeeded("never returned");
        }

        var leader = cache.Coalesce(Key, LeaderRead, leaderToken.Token);
        var waiter = cache.Coalesce(
            Key,
            () => Task.FromResult(Result<string>.Succeeded("the waiter's own read")),
            TestContext.Current.CancellationToken);

        leaderToken.Cancel();
        release.SetResult();

        await Should.ThrowAsync<OperationCanceledException>(leader);
        var result = await waiter;

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe("the waiter's own read");
    }

    // FDW-10081: a connection returns the cancel instead of throwing it, and it was handed to every caller waiting on the read.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ALeaderWhoseReadReturnsACancelDoesNotCancelAWaiter()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leaderToken = new CancellationTokenSource();

        async Task<Result<string>> LeaderRead()
        {
            await release.Task;
            return Cancelled.From();
        }

        var leader = cache.Coalesce(Key, LeaderRead, leaderToken.Token);
        var waiter = cache.Coalesce(
            Key,
            () => Task.FromResult(Result<string>.Succeeded("the waiter's own read")),
            TestContext.Current.CancellationToken);

        await leaderToken.CancelAsync();
        release.SetResult();

        (await leader).IsCancelled.ShouldBeTrue();
        (await waiter).ShouldHaveSucceeded().ShouldBe("the waiter's own read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task AWaiterThatIsCancelledStopsWaitingWithoutCancellingTheLeadersRead()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        using var waiterToken = new CancellationTokenSource();

        async Task<Result<string>> Read()
        {
            Interlocked.Increment(ref runs);
            await release.Task;
            return Result<string>.Succeeded("the leader's read");
        }

        var leader = cache.Coalesce(Key, Read, TestContext.Current.CancellationToken);
        var waiter = cache.Coalesce(Key, Read, waiterToken.Token);

        waiterToken.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(waiter);
        leader.IsCompleted.ShouldBeFalse();

        release.SetResult();
        var result = await leader;

        runs.ShouldBe(1);
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe("the leader's read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TheWaitersOfACancelledLeaderShareOneNewRead()
    {
        // Five joins of the leader's read, then each of the five waiters either joins the new read or runs its own.
        var arrivals = 0;
        var allArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Arrived()
        {
            if (Interlocked.Increment(ref arrivals) == 10)
                allArrived.SetResult();
        }

        var cache = Cache(Arrived);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var again = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leaderToken = new CancellationTokenSource();
        var runs = 0;

        async Task<Result<string>> LeaderRead()
        {
            await release.Task;
            leaderToken.Token.ThrowIfCancellationRequested();
            return Result<string>.Succeeded("never returned");
        }

        async Task<Result<string>> WaiterRead()
        {
            Interlocked.Increment(ref runs);
            Arrived();
            await again.Task;
            return Result<string>.Succeeded("one new read");
        }

        var leader = cache.Coalesce(Key, LeaderRead, leaderToken.Token);
        var waiters = Enumerable.Range(0, 5).Select(_ => cache.Coalesce(Key, WaiterRead, TestContext.Current.CancellationToken)).ToArray();

        await leaderToken.CancelAsync();
        release.SetResult();
        await Should.ThrowAsync<OperationCanceledException>(leader);
        await allArrived.Task.WaitAsync(TestContext.Current.CancellationToken);
        again.SetResult();
        var results = await Task.WhenAll(waiters);

        runs.ShouldBe(1);
        results.Select(result => result.ShouldHaveSucceeded()).ShouldAllBe(value => value == "one new read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TheFailureACancelledLeaderAnswersIsNotGivenToItsWaiters()
    {
        var cache = Cache();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var leaderToken = new CancellationTokenSource();

        async Task<Result<string>> LeaderRead()
        {
            await release.Task;
            return Failure.From(new GenericMessage("the leader was cancelled"));
        }

        var leader = cache.Coalesce(Key, LeaderRead, leaderToken.Token);
        var waiter = cache.Coalesce(
            Key, () => Task.FromResult(Result<string>.Succeeded("the waiter's own read")), TestContext.Current.CancellationToken);

        await leaderToken.CancelAsync();
        release.SetResult();

        (await leader).IsSuccess.ShouldBeFalse();
        (await waiter).ShouldHaveSucceeded().ShouldBe("the waiter's own read");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task TheWaitersOfAFailedBuildShareOneMoreBuild()
    {
        // The first build and five joins of it, then each of the five waiters either joins the next build or runs its own.
        var arrivals = 0;
        var allArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Arrived()
        {
            if (Interlocked.Increment(ref arrivals) == 11)
                allArrived.SetResult();
        }

        var cache = Cache(Arrived);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var again = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;

        async Task<Result<string>> Build()
        {
            Arrived();
            if (Interlocked.Increment(ref runs) == 1)
            {
                await release.Task;
                return Failure.From(new GenericMessage("the first build broke"));
            }

            await again.Task;
            return Result<string>.Succeeded("built");
        }

        var calls = Enumerable.Range(0, 6).Select(_ => cache.CoalesceBuild(Key, Build, TestContext.Current.CancellationToken)).ToArray();
        release.SetResult();
        (await calls[0]).IsSuccess.ShouldBeFalse();
        await allArrived.Task.WaitAsync(TestContext.Current.CancellationToken);
        again.SetResult();
        var waiters = await Task.WhenAll(calls.Skip(1));

        runs.ShouldBe(2);
        waiters.Select(result => result.ShouldHaveSucceeded()).ShouldAllBe(value => value == "built");
    }
}
