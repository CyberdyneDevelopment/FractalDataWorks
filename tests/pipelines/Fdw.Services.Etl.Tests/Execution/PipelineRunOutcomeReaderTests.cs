using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The reader of a pipeline's run outcomes for the failure rule (FDW-3864): a success ends the count, a failure counts unless its recorded kind says transient, a failure
/// with no recorded kind counts as unclassified, and runs that did not succeed, fail or time out are never asked for (FDW-10851).
/// </summary>
public sealed class PipelineRunOutcomeReaderTests
{
    private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Done = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, object?> Row(Guid id, string status, DateTimeOffset? completed) => new()
    {
        ["Id"] = id,
        ["Status"] = status,
        ["TenantId"] = Tenant,
        ["PipelineName"] = "Orders",
        ["StartedAt"] = (completed ?? Done).AddMinutes(-1),
        ["CompletedAt"] = completed,
    };

    private static Mock<IDataGateway> Gateway(params Dictionary<string, object?>[] rows)
    {
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<QueryCommand<Dictionary<string, object?>>>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(rows));
        return gateway;
    }

    // The run table: a read is answered with the rows its filter matches, newest first, in the page it asks for.
    private static Mock<IDataGateway> Store(IReadOnlyList<Dictionary<string, object?>> rows)
    {
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<QueryCommand<Dictionary<string, object?>>>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                var query = (QueryCommand<Dictionary<string, object?>>)command;
                var paging = query.Paging.ShouldNotBeNull();
                return Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([.. rows
                    .Where(row => FilterNodeKinds.Matches(query.Filter!.Root!, condition => ((FilterOperatorBase)condition.Operator).Matches(row[condition.PropertyName], condition.Value)))
                    .OrderByDescending(row => (DateTimeOffset)row["StartedAt"]!)
                    .Skip(paging.Skip)
                    .Take(paging.Take!.Value)]);
            });
        return gateway;
    }

    // The history the count reads: the reader over the run table, with a tracker that recorded no kind for any run.
    private sealed class History(Mock<IDataGateway> store) : IPipelineRunHistory
    {
        public Task<Result<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default)
        {
            var tracker = new Mock<IExecutionTracker>();
            tracker.Setup(t => t.GetEvents(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<IExecutionEvent>>.Succeeded([]));
            return PipelineRunOutcomeReader.Page(store.Object, tracker.Object, NullLogger<History>.Instance, "Ops", tenantId, pipelineName, skip, take, cancellationToken);
        }
    }

    private static IExecutionEvent Kind(bool transient, string category, string code, bool refused = false)
    {
        var data = new Dictionary<string, object?> { ["transient"] = transient, ["category"] = category, ["code"] = code, ["refused"] = refused };
        var item = new Mock<IExecutionEvent>();
        item.SetupGet(e => e.EventType).Returns(RunFailureClassification.Event);
        item.SetupGet(e => e.Data).Returns(data);
        return item.Object;
    }

    private static Mock<IExecutionTracker> Tracker(Guid id, params IExecutionEvent[] events)
    {
        var tracker = new Mock<IExecutionTracker>();
        tracker.Setup(t => t.GetEvents(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IExecutionEvent>>.Succeeded(events));
        return tracker;
    }

    private static Task<Result<IReadOnlyList<PipelineRunOutcome>>> Read(Mock<IDataGateway> gateway, Mock<IExecutionTracker> tracker) =>
        PipelineRunOutcomeReader.Page(gateway.Object, tracker.Object, NullLogger<History>.Instance, "Ops", Tenant, "Orders", 0, 10, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheRunsAreReadByTheirTenantAndTheirPipelineTogether()
    {
        var gateway = Gateway();

        await Read(gateway, new Mock<IExecutionTracker>());

        var asked = gateway.Invocations.ShouldHaveSingleItem().Arguments[0].ShouldBeOfType<QueryCommand<Dictionary<string, object?>>>();
        var terms = asked.Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        terms.Operator.ShouldBe(LogicalOperator.And);
        terms.Nodes.Cast<FilterCondition>().Take(2).Select(term => (term.PropertyName, term.Value)).ShouldBe([("TenantId", (object?)Tenant), ("PipelineName", "Orders")]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunWhoseKindIsACancelIsNotCounted()
    {
        // FDW-6065: a cancel was classified as an unclassified failure, which a threshold counts. Its kind is now recorded as not counted and is read so.
        var id = Guid.NewGuid();
        var cancelled = RunFailureClassification.Of(Cancelled.From(new GenericMessage("the run was cancelled")));
        var item = new Mock<IExecutionEvent>();
        item.SetupGet(e => e.EventType).Returns(RunFailureClassification.Event);
        item.SetupGet(e => e.Data).Returns(cancelled.ToEventData());

        var read = await Read(Gateway(Row(id, "Failed", Done)), Tracker(id, item.Object));

        read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem().Counts.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARefusedRunDoesNotCountEvenWhenItsCategoryIsNotTransient()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "Failed", Done)), Tracker(id, Kind(false, "Conflict", "CONN-40001", refused: true)));

        var outcome = read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        outcome.Succeeded.ShouldBeFalse();
        outcome.Counts.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ASuccessfulRunIsASuccess()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "Succeeded", Done)), Tracker(id));

        var outcome = read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        outcome.Succeeded.ShouldBeTrue();
        outcome.At.ShouldBe(Done);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AFailureThatIsNotTransientCountsAndCarriesItsCategoryAndCode()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "Failed", Done)), Tracker(id, Kind(false, "Validation", "FDW-20000")));

        var outcome = read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        outcome.Succeeded.ShouldBeFalse();
        outcome.Counts.ShouldBeTrue();
        outcome.Category.ShouldBe("Validation");
        outcome.Code.ShouldBe("FDW-20000");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ATransientFailureDoesNotCount()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "Failed", Done)), Tracker(id, Kind(true, "Dependency", "FDW-71000")));

        read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem().Counts.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AFailureWithNoRecordedKindCountsAsUnclassified()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "Failed", Done)), Tracker(id));

        var outcome = read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        outcome.Counts.ShouldBeTrue();
        outcome.Category.ShouldBeNull();
        outcome.Code.ShouldBeNull();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData("Running")]
    [InlineData("Cancelled")]
    [InlineData("Interrupted")]
    [InlineData("Pending")]
    public async Task ARunThatIsNotFinishedOrWasCutOffIsLeftOut(string status)
    {
        var read = await Read(Store([Row(Guid.NewGuid(), status, null)]), new Mock<IExecutionTracker>());

        read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData("Cancelled")]
    [InlineData("Interrupted")]
    [InlineData("Running")]
    public async Task FailuresOnBothSidesOfTwentyRunsThatDidNotCountAreCountedTogether(string between)
    {
        string[] newestFirst = ["Failed", .. Enumerable.Repeat(between, 20), "Failed", "Failed", "Succeeded", "Failed"];

        var counted = await PipelineFailureHistory.Count(
            new History(Store([.. newestFirst.Select((status, age) => Row(Guid.NewGuid(), status, Done.AddMinutes(-age)))])),
            Tenant, "Orders", null, true, true, TestContext.Current.CancellationToken);

        var count = counted.ShouldHaveSucceeded();
        count.Count.ShouldBe(3);
        count.Ended.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AFinishedRunWithNoCompletionTimeFailsTheReadRatherThanBeingPlacedByGuess()
    {
        var read = await Read(Gateway(Row(Guid.NewGuid(), "Failed", null)), new Mock<IExecutionTracker>());

        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatTimedOutIsReadAsTimedOutWithoutAFailureEventAndDoesNotCountByItself()
    {
        var id = Guid.NewGuid();

        var read = await Read(Gateway(Row(id, "TimedOut", Done)), Tracker(id));

        var outcome = read.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        outcome.TimedOut.ShouldBeTrue();
        outcome.Succeeded.ShouldBeFalse();
        outcome.Counts.ShouldBeFalse();
        outcome.Code.ShouldBe("TimedOut");
    }
}
