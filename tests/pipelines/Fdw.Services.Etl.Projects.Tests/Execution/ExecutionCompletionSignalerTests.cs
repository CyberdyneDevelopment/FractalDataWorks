using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Tests.Execution;

/// <summary>
/// The signaler hands a waiter the run's outcome whole (FDW-6065), where it handed a bool: a cancelled run reaches its waiter as cancelled, and the waiter's own
/// cancel ends its wait as cancelled, not as a failed run.
/// </summary>
public sealed class ExecutionCompletionSignalerTests
{
    private static readonly Guid Run = Guid.Parse("77777777-0000-0000-0000-000000000007");

    private static ExecutionCompletionSignaler Sut() => new(NullLogger<ExecutionCompletionSignaler>.Instance);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ACancelledRunReachesItsWaiterAsCancelled()
    {
        var signaler = Sut();
        signaler.Register(Run);
        var waiting = signaler.Await(Run, TestContext.Current.CancellationToken);

        signaler.Signal(Run, Cancelled.From(new GenericMessage("the run was cancelled")));
        var ended = await waiting;

        ended.IsCancelled.ShouldBeTrue(ended.CurrentMessage);
        ended.IsFailure.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AFailedRunReachesItsWaiterAsItsFailure()
    {
        var signaler = Sut();
        signaler.Register(Run);
        var waiting = signaler.Await(Run, TestContext.Current.CancellationToken);

        signaler.Signal(Run, Failure.From(new GenericMessage("the run failed")));
        var ended = await waiting;

        ended.IsFailure.ShouldBeTrue();
        ended.CurrentMessage.ShouldBe("the run failed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheWaitersOwnCancelEndsTheWaitAsCancelled()
    {
        var signaler = Sut();
        signaler.Register(Run);
        using var cancel = new CancellationTokenSource();
        var waiting = signaler.Await(Run, cancel.Token);

        await cancel.CancelAsync();
        var ended = await waiting;

        ended.IsCancelled.ShouldBeTrue(ended.CurrentMessage);
        ended.FirstFailureMessage().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AWaitForARunNeverRegisteredIsAFailure()
    {
        var ended = await Sut().Await(Run, TestContext.Current.CancellationToken);

        ended.IsFailure.ShouldBeTrue();
        ended.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PROJECTS-91008");
    }
}
