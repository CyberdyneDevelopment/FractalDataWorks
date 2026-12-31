using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Services.Etl.Abstractions.Execution;
using Microsoft.Data.SqlClient;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The records of a run beside another run's that are not committed yet: neither waits for the other, so neither ends the other as a deadlock victim.</summary>
public sealed class RealMsSqlExecutionRecordsTests(PipelineRunDatabaseFixture database) : IClassFixture<PipelineRunDatabaseFixture>
{
    private const string OthersRecords = """
        BEGIN TRANSACTION;
        DECLARE @item UNIQUEIDENTIFIER = NEWID();
        INSERT ops.ExecutionItem (Id, RootExecutionItemId, ItemType, [Name], State, TenantId) VALUES (@item, @item, 'Job', 'other', 'Running', NEWID());
        INSERT ops.ExecutionEvent (Id, ExecutionItemId, SequenceNumber, EventType) VALUES (NEWID(), @item, 1, 'Created');
        """;

    [Theory]
    [InlineData(6)]
    [InlineData(120)]
    public async Task ABatchIsWrittenWhileAnotherRunsRecordsAreNotCommitted(int stages)
    {
        var tenant = Guid.NewGuid();
        var host = await PipelineRunHostRig.Create(database, Guid.NewGuid());
        var run = await host.Accept(new PipelineFireKey(tenant, $"{Guid.NewGuid():D}", DateTimeOffset.UtcNow.AddMinutes(-1)));
        var id = run.ShouldHaveSucceeded().Run;
        host.ActAsSystemOf(tenant);
        var held = (await host.Tracker.Hold(id, TestContext.Current.CancellationToken)).ShouldHaveSucceeded();
        await using var other = await database.Open();
        await using var records = new SqlCommand(OthersRecords, other);
        await records.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        var written = await host.Tracker.Write([.. Enumerable.Range(0, stages).Select(stage => Stage(held, stage))], TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        host.Gateway.Errors.ShouldBeEmpty();
        host.Gateway.Statements.ShouldNotContain(statement => statement.StartsWith("BULK", StringComparison.Ordinal));
        (await database.Rows("SELECT e.Id FROM ops.ExecutionEvent e JOIN ops.ExecutionItem i ON i.Id = e.ExecutionItemId WHERE i.ParentExecutionItemId = @run", ("@run", id)))
            .Count.ShouldBe(stages * 4);
    }

    // A stage with four events: created, started, a line and its end.
    private static ExecutionItemWrite Stage(HeldExecutionItem run, int number)
        => ExecutionItemWrite.Starting(new ExecutionItemStart(Guid.CreateVersion7(), ExecutionItemTypes.ByName("Stage"), $"stage {number}", ExecutionStateTypes.ByName("Running")), run) with
        {
            Events = [new ExecutionEventEntry("Note", "a line", null, null)],
            End = new ExecutionItemEnd(ExecutionStateTypes.ByName("Completed"), DateTimeOffset.UtcNow, null, null),
        };
}
