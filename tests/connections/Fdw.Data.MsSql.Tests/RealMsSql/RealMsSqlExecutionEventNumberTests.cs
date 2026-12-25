using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// Two writers of one execution against a real SQL Server (FDW-9639): two hosts over the scratch database of <see cref="PipelineRunDatabaseFixture"/>, each with a
/// tracker of its own, write events of one run at the same moment. The unique index on the run and the number refuses a number the other writer took first, and the
/// tracker writes the event again after the newest number, so no event is lost and no number is used twice. In 1.9.0 a record written while the run moved to its next
/// state failed on the duplicate key and was lost.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlExecutionEventNumberTests(PipelineRunDatabaseFixture fixture) : IClassFixture<PipelineRunDatabaseFixture>
{
    private const int Rounds = 12;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoHostsThatRecordEventsOfOneRunAtOnceKeepEveryEventEachUnderANumberOfItsOwn()
    {
        var (first, second, tenant) = await TwoHosts();
        first.ActAsSystemOf(tenant);
        var run = await Run(first, tenant);

        for (var round = 0; round < Rounds; round++)
        {
            var answers = await Task.WhenAll(Record(first, run, "first.wrote"), Record(second, run, "second.wrote"));
            answers.ShouldAllBe(answer => answer.IsSuccess, string.Join("; ", answers.Select(answer => answer.CurrentMessage)));
        }

        var events = await Events(run);
        events.Count(e => string.Equals(e.Type, "first.wrote", StringComparison.Ordinal)).ShouldBe(Rounds);
        events.Count(e => string.Equals(e.Type, "second.wrote", StringComparison.Ordinal)).ShouldBe(Rounds);
        events.Select(e => e.Number).ShouldBe(Enumerable.Range(1, events.Count));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARecordWrittenWhileAnotherHostMovesTheRunToItsNextStateIsKeptWithTheMove()
    {
        var (first, second, tenant) = await TwoHosts();
        first.ActAsSystemOf(tenant);

        for (var round = 0; round < Rounds; round++)
        {
            var run = await Run(first, tenant);
            var answers = await Task.WhenAll(
                first.Tracker.TransitionState(run, ExecutionStateTypes.Triggered, "Pipeline execution triggered", "EtlServer", TestContext.Current.CancellationToken),
                Record(second, run, "PromptRunStarted"));
            answers.ShouldAllBe(answer => answer.IsSuccess, string.Join("; ", answers.Select(answer => answer.CurrentMessage)));

            var events = await Events(run);
            events.Count(e => string.Equals(e.Type, "PromptRunStarted", StringComparison.Ordinal)).ShouldBe(1);
            events.Select(e => e.Number).ShouldBe(Enumerable.Range(1, events.Count));
            var item = await fixture.Rows("SELECT State FROM ops.ExecutionItem WHERE Id = @Run", ("Run", run));
            ((string)item.ShouldHaveSingleItem()["State"]!).ShouldBe(ExecutionStateTypes.Triggered.Name);
        }
    }

    private static async Task<IGenericResult> Record(PipelineRunHostRig host, Guid run, string type)
        => await host.Tracker.RecordEvent(run, type, cancellationToken: TestContext.Current.CancellationToken);

    private async Task<(PipelineRunHostRig First, PipelineRunHostRig Second, Guid Tenant)> TwoHosts()
    {
        fixture.RequireDatabase();
        var tenant = Guid.NewGuid();
        var host = Guid.NewGuid();
        return (await PipelineRunHostRig.Create(fixture, host), await PipelineRunHostRig.Create(fixture, host), tenant);
    }

    // A run the first host accepts, Scheduled, with the events of its acceptance.
    private static async Task<Guid> Run(PipelineRunHostRig host, Guid tenant)
    {
        var accepted = await host.Accept(new PipelineFireKey(tenant, $"events:{Guid.NewGuid():N}", DateTimeOffset.UtcNow));
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        return accepted.Value.Run;
    }

    private async Task<List<(string Type, int Number)>> Events(Guid run)
    {
        var rows = await fixture.Rows("SELECT EventType, SequenceNumber FROM ops.ExecutionEvent WHERE ExecutionItemId = @Run ORDER BY SequenceNumber", ("Run", run));
        return [.. rows.Select(row => ((string)row["EventType"]!, (int)row["SequenceNumber"]!))];
    }
}
