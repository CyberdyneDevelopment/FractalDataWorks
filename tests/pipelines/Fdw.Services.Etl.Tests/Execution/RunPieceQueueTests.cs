using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The pieces of a run on a host that answers for one that cannot be written: they are written in order while the steps go on, and the host's answer carries the run on, writes the piece again or stops the run.
/// </summary>
public sealed class RunPieceQueueTests
{
    private static readonly FlowRunIdentity Run = new(Guid.NewGuid(), Guid.NewGuid(), []) { PersonId = Guid.NewGuid() };

    private sealed class Store : IRunStream
    {
        public List<string?> Texts { get; } = [];

        public int Tries { get; private set; }

        public int FailuresLeft { get; set; }

        public Task Open { get; set; } = Task.CompletedTask;

        public List<string?> ForPersonAlone { get; } = [];

        public Task<IGenericResult> WriteForPersonAlone(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default)
        {
            ForPersonAlone.Add(text);
            return Write(identity, kind, step, text, cancellationToken);
        }

        public async Task<IGenericResult> Write(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default)
        {
            await Open.WaitAsync(cancellationToken);
            Tries++;
            identity.StreamRetention.ShouldBe(TimeSpan.FromHours(1), "a piece that carries no retention is given the run's, so its write reads no setting");
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                return GenericResult.Failure(new GenericMessage("the store is down"));
            }

            Texts.Add(text);
            return GenericResult.Success();
        }

        public Task<IGenericResult<IReadOnlyList<RunStreamPiece>>> ReadAfter(Guid tenantId, Guid person, Guid executionId, long afterSequence, int? take, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("the queue only writes");
    }

    private sealed class Host(Func<RunPieceFailure, IGenericResult<IRunPieceAnswer>> answer) : IRunPieceFailures
    {
        public List<RunPieceFailure> Asked { get; } = [];

        public Task<IGenericResult<IRunPieceAnswer>> Answer(RunPieceFailure failure, CancellationToken cancellationToken = default)
        {
            Asked.Add(failure);
            return Task.FromResult(answer(failure));
        }
    }

    private static Host Answers(string name) => new(_ => GenericResult<IRunPieceAnswer>.Success(RunPieceAnswers.ByName(name)));

    private static RunPieceQueue Queue(IRunStream store, IRunPieceFailures host, int capacity = 100, int settleSeconds = 30) =>
        new(store, host, new RunPieceQueueSettings(capacity, TimeSpan.FromSeconds(settleSeconds), TimeSpan.FromHours(1)), _ => { }, NullLogger.Instance);

    private static async Task<IGenericResult> Write(RunPieceQueue queue, string text) =>
        (await queue.Take(new RunPieceToWrite(Run, RunStreamKinds.Text, "answer", text), TestContext.Current.CancellationToken)).ShouldNotBeNull();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APieceForThePersonAloneStaysOneWhileItWaitsAndKeepsItsPlace()
    {
        var store = new Store();
        await using var queue = Queue(store, Answers("Stop"));

        await Write(queue, "a");
        await queue.Take(new RunPieceToWrite(Run, RunStreamKinds.Text, "answer", "private", ForPersonAlone: true), TestContext.Current.CancellationToken);
        await Write(queue, "b");
        (await queue.Settled(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        store.Texts.ShouldBe(["a", "private", "b"]);
        store.ForPersonAlone.ShouldBe(["private"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStepDoesNotWaitForItsPiecesAndTheyAreWrittenInOrder()
    {
        var open = new TaskCompletionSource();
        var store = new Store { Open = open.Task };
        await using var queue = Queue(store, Answers("Stop"));

        foreach (var text in new[] { "a", "b", "c", "d" })
            (await Write(queue, text)).IsSuccess.ShouldBeTrue();
        store.Texts.ShouldBeEmpty("the store has not answered yet, and the steps went on");

        open.SetResult();
        (await queue.Settled(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        store.Texts.ShouldBe(["a", "b", "c", "d"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AHostThatCarriesOnLosesTheFailedPieceOnly()
    {
        var store = new Store { FailuresLeft = 1 };
        var host = Answers("CarryOn");
        await using var queue = Queue(store, host);

        await Write(queue, "a");
        await Write(queue, "b");

        (await queue.Settled(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        store.Texts.ShouldBe(["b"]);
        var told = host.Asked.ShouldHaveSingleItem();
        (told.ExecutionId, told.TenantId, told.StepName, told.Kind, told.Attempt).ShouldBe((Run.ExecutionId, Run.TenantId, "answer", RunStreamKinds.Text, 1));
        told.Failure.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APieceTriedAgainIsWrittenBeforeTheOnesMadeAfterIt()
    {
        var store = new Store { FailuresLeft = 2 };
        var host = Answers("TryAgain");
        await using var queue = Queue(store, host);

        await Write(queue, "a");
        await Write(queue, "b");

        (await queue.Settled(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        store.Texts.ShouldBe(["a", "b"]);
        host.Asked.ConvertAll(failure => failure.Attempt).ShouldBe([1, 2]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoppedRunIsRefusedItsNextPieceAndWritesNoMore()
    {
        var store = new Store { FailuresLeft = 1 };
        await using var queue = Queue(store, Answers("Stop"));

        await Write(queue, "a");
        var settled = await queue.Settled(TestContext.Current.CancellationToken);
        var next = await Write(queue, "b");

        settled.IsFailure.ShouldBeTrue();
        next.IsFailure.ShouldBeTrue();
        next.CurrentMessage.ShouldBe("the store is down");
        store.Tries.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AHostThatCannotAnswerStopsTheRun()
    {
        await using var queue = Queue(new Store { FailuresLeft = 1 }, new Host(_ => GenericResult<IRunPieceAnswer>.Failure(new GenericMessage("no answer"))));

        await Write(queue, "a");

        (await queue.Settled(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFullQueueMakesTheStepWaitForRoom()
    {
        var open = new TaskCompletionSource();
        var store = new Store { Open = open.Task };
        await using var queue = Queue(store, Answers("Stop"), capacity: 1);

        await Write(queue, "a");
        var second = Write(queue, "b");
        second.IsCompleted.ShouldBeFalse();

        open.SetResult();
        (await second).IsSuccess.ShouldBeTrue();
        await queue.Settled(TestContext.Current.CancellationToken);
        store.Texts.ShouldBe(["a", "b"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APieceNotWrittenInTimeIsGivenUpSoNoneIsWrittenAfterTheRunEnded()
    {
        var open = new TaskCompletionSource();
        var store = new Store { Open = open.Task };
        var queue = Queue(store, Answers("CarryOn"), settleSeconds: 1);
        await Write(queue, "a");

        (await queue.Settled(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        await queue.DisposeAsync();
        open.SetResult();
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

        store.Texts.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteThatThrowsStopsTheRun()
    {
        await using var queue = Queue(new Store { Open = Task.FromException(new InvalidOperationException("broken")) }, Answers("CarryOn"));

        await Write(queue, "a");

        (await queue.Settled(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Write(queue, "b")).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AClosedQueueTakesNoPiece()
    {
        var closed = 0;
        var queue = new RunPieceQueue(new Store(), Answers("Stop"), new RunPieceQueueSettings(1, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1)), _ => closed++, NullLogger.Instance);
        await Write(queue, "a");

        await queue.DisposeAsync();

        closed.ShouldBe(1);
        (await queue.Take(new RunPieceToWrite(Run, RunStreamKinds.Text, null, "b"), TestContext.Current.CancellationToken)).ShouldBeNull("the piece is then written at once");
    }
}
