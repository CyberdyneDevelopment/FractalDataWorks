using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Creation;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Creation;

/// <summary>The one way a thing is created with its parts: checked first, then written, then finished or undone whole, whatever the caller does (FDW-5271, FDW-8710).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Services")]
public sealed class CreationRunTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private readonly List<string> _calls = [];

    private Task<Result> Row(string what, bool succeeds = true)
    {
        _calls.Add(what);
        return Task.FromResult<Result>(succeeds ? Result.Succeeded() : Failure.From(new GenericMessage($"could not {what}")));
    }

    private Task<Result<Guid>> Run(RecordedRequest request, IEnumerable<ICreatedWith<RecordedRequest>> makers, bool writes = true, bool deletes = true, CancellationToken token = default)
        => CreationRun.Run(request, Id, "thing 'a'", makers, _ => Row("write", writes), _ => Row("delete", deletes), NullLogger<CreationRunTests>.Instance, token);

    [Fact]
    public async Task ThePartsAskedForAreCheckedThenTheRecordIsWrittenThenThePartsAreMadeInTheirOrder()
    {
        var made = await Run(new RecordedRequest("late", "early"), [new RecordedPart("late", 20, _calls), new RecordedPart("early", 10, _calls), new RecordedPart("other", 5, _calls)], token: TestContext.Current.CancellationToken);

        made.ShouldHaveSucceeded().ShouldBe(Id);
        _calls.ShouldBe(["check early", "check late", "write", "make early", "make late"]);
    }

    [Fact]
    public async Task APartNothingInTheHostMakesIsRefusedBeforeAnythingIsCheckedOrWritten()
    {
        var made = await Run(new RecordedRequest("early", "missing"), [new RecordedPart("early", 10, _calls)], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("missing");
        _calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task APartThatRefusesTheRequestLeavesNothingWritten()
    {
        var made = await Run(new RecordedRequest("early", "late"), [new RecordedPart("early", 10, _calls), new RecordedPart("late", 20, _calls, allows: false)], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        _calls.ShouldBe(["check early", "check late"]);
    }

    [Fact]
    public async Task ARequestCancelledBeforeTheFirstWriteWritesNothing()
    {
        using var dropped = new CancellationTokenSource();
        await dropped.CancelAsync();

        var made = await Run(new RecordedRequest("early"), [new RecordedPart("early", 10, _calls)], token: dropped.Token);

        made.IsCancelled.ShouldBeTrue(made.CurrentMessage);
        _calls.ShouldNotContain("write");
    }

    [Fact]
    public async Task ARequestDroppedAfterTheFirstWriteIsFinishedAndNoPartIsGivenTheCallersToken()
    {
        using var dropped = new CancellationTokenSource();
        var part = new RecordedPart("early", 10, _calls);

        var made = await CreationRun.Run(
            new RecordedRequest("early"), Id, "thing 'a'", [part],
            async _ =>
            {
                await dropped.CancelAsync();
                return await Row("write");
            },
            _ => Row("delete"), NullLogger<CreationRunTests>.Instance, dropped.Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        part.SawALiveToken.ShouldBeFalse();
        _calls.ShouldBe(["check early", "write", "make early"]);
    }

    [Fact]
    public async Task ARecordThatCannotBeWrittenMakesNoPartAndRemovesNothing()
    {
        var made = await Run(new RecordedRequest("early"), [new RecordedPart("early", 10, _calls)], writes: false, token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        _calls.ShouldBe(["check early", "write"]);
    }

    [Fact]
    public async Task APartThatFailsIsRemovedWithEverythingMadeBeforeItNewestFirstAndItsOwnFailureIsAnswered()
    {
        var made = await Run(
            new RecordedRequest("a", "b", "c"),
            [new RecordedPart("a", 1, _calls), new RecordedPart("b", 2, _calls, makes: false), new RecordedPart("c", 3, _calls)], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("b would not make");
        _calls.ShouldBe(["check a", "check b", "check c", "write", "make a", "make b", "remove b", "remove a", "delete"]);
    }

    [Fact]
    public async Task ARemovalThatFailsDoesNotStopTheNextOneAndTheAnswerNamesWhatWasLeft()
    {
        var made = await Run(
            new RecordedRequest("a", "b"),
            [new RecordedPart("a", 1, _calls, removes: false), new RecordedPart("b", 2, _calls, makes: false)], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("left half made");
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("removed again: a;");
        _calls.ShouldBe(["check a", "check b", "write", "make a", "make b", "remove b", "remove a", "delete"]);
    }

    [Fact]
    public async Task ACancelledRemovalCountsAsLeftAndTheAnswerIsThePartsFailure()
    {
        var made = await Run(
            new RecordedRequest("a", "b"),
            [new RecordedPart("a", 1, _calls, cancelledAt: "remove"), new RecordedPart("b", 2, _calls, makes: false)], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.Messages[0].Message.ShouldBe("b would not make");
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("removed again: a;");
        _calls.ShouldBe(["check a", "check b", "write", "make a", "make b", "remove b", "remove a", "delete"]);
    }

    [Fact]
    public async Task ACancelledPartThatIsRemovedWholeAnswersTheCancel()
    {
        var made = await Run(new RecordedRequest("a"), [new RecordedPart("a", 1, _calls, cancelledAt: "make")], token: TestContext.Current.CancellationToken);

        made.IsCancelled.ShouldBeTrue(made.CurrentMessage);
        _calls.ShouldBe(["check a", "write", "make a", "remove a", "delete"]);
    }

    [Fact]
    public async Task ACancelledPartThatIsNotRemovedAnswersWhatWasLeft()
    {
        var made = await Run(
            new RecordedRequest("a"), [new RecordedPart("a", 1, _calls, removes: false, cancelledAt: "make")], token: TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue(made.CurrentMessage);
        made.CurrentMessage.ShouldNotBeNull().ShouldContain("removed again: a;");
    }

    [Fact]
    public async Task ACancelledRemovalOfACreatedThingIsAFailureWithWhatWasLeft()
    {
        var removed = await CreationRun.Remove(
            new RecordedRequest("a"), Id, "thing 'a'", [new RecordedPart("a", 1, _calls, cancelledAt: "remove")], _ => Row("delete"), NullLogger<CreationRunTests>.Instance);

        removed.IsFailure.ShouldBeTrue(removed.CurrentMessage);
        removed.CurrentMessage.ShouldNotBeNull().ShouldContain("removed again: a;");
        _calls.ShouldBe(["remove a", "delete"]);
    }

    [Fact]
    public async Task RemovingACreatedThingRemovesItsPartsNewestFirstThenItsRecord()
    {
        var removed = await CreationRun.Remove(
            new RecordedRequest("a", "b"), Id, "thing 'a'", [new RecordedPart("a", 1, _calls), new RecordedPart("b", 2, _calls)], _ => Row("delete"), NullLogger<CreationRunTests>.Instance);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        _calls.ShouldBe(["remove b", "remove a", "delete"]);
    }
}
