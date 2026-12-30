using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.ErrorHandlers;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The stored records of a failed run (FDW-11119).</summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlFailedRunRecordTests(PipelineRunDatabaseFixture fixture) : IClassFixture<PipelineRunDatabaseFixture>
{
    // As long as the short column.
    private const string Marker = "PLUMMARKER";

    private const string Cell = Marker + "-4821-of-one-row";

    // The script of the release notes, for records written before. The events are cleared first: they are matched on the item's message.
    private static readonly string[] Cleanup =
    [
        "UPDATE etl.PipelineExecution SET ErrorMessage = 'Cleared' WHERE [Status] = 'Failed' AND ErrorMessage IS NOT NULL;",
        "UPDATE e SET [Message] = 'Cleared' FROM ops.ExecutionEvent e JOIN ops.ExecutionItem i ON i.Id = e.ExecutionItemId WHERE i.State = 'Failed' AND e.[Message] = i.ResultMessage;",
        "UPDATE ops.ExecutionItem SET ResultMessage = 'Cleared' WHERE State = 'Failed' AND ResultMessage IS NOT NULL;",
        "UPDATE sched.ScheduleHistory SET ErrorMessage = 'Cleared' WHERE ErrorMessage IS NOT NULL;",
    ];

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(true, "Failed")]
    [InlineData(false, "Succeeded")]
    public async Task ARunWithRolesDoesNotRunContentChangedSinceItWasStarted(bool changed, string status)
    {
        fixture.RequireDatabase();
        var tenant = Guid.NewGuid();
        var host = await PipelineRunHostRig.Create(fixture, Guid.NewGuid());
        var fireTime = DateTimeOffset.UtcNow;
        var accepted = await host.Accept(new PipelineFireKey(tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime));
        accepted.HasSucceeded(out var taken).ShouldBeTrue(accepted.CurrentMessage);
        var work = new PipelineRunWork();
        var running = host.Run(taken.Run, tenant, work, changed);
        if (!changed)
        {
            await work.HasBegun();
            work.End("finishes");
        }

        await running.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        var history = (await fixture.Rows("SELECT Status, ErrorMessage FROM etl.PipelineExecution WHERE Id = @run", ("@run", taken.Run))).ShouldHaveSingleItem();
        history["Status"].ShouldBe(status);
        work.IsBegun.ShouldBe(!changed);
        if (changed)
            history["ErrorMessage"].ShouldBeOfType<string>().ShouldContain("changed after the run was started");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(245, "SELECT CAST(Source AS int) FROM {table}")]
    [InlineData(2628, "UPDATE {table} SET Short = Source")]
    public async Task AFailedRunKeepsTheErrorNumberAndNotTheTextOfTheServer(int number, string statement)
    {
        fixture.RequireDatabase();
        var table = $"dbo.[Cells{number.ToString(CultureInfo.InvariantCulture)}]";
        var sql = statement.Replace("{table}", table, StringComparison.Ordinal);
        var refused = await Refusal(table, sql);
        refused.Number.ShouldBe(number);
        refused.Message.ShouldContain(Marker);

        var tenant = Guid.NewGuid();
        var host = await PipelineRunHostRig.Create(fixture, Guid.NewGuid());
        var fireTime = DateTimeOffset.UtcNow;
        var accepted = await host.Accept(new PipelineFireKey(tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime));
        accepted.HasSucceeded(out var taken).ShouldBeTrue(accepted.CurrentMessage);
        var run = taken.Run;
        var work = new PipelineRunWork();
        work.FailWith(Failure.From(SqlErrorHandlers.FailureMessages(NullLogger.Instance, refused, sql)[0]));

        await host.Run(run, tenant, work).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        var history = (await fixture.Rows("SELECT Status, ErrorMessage FROM etl.PipelineExecution WHERE Id = @run", ("@run", run))).ShouldHaveSingleItem();
        history["Status"].ShouldBe("Failed");
        var kept = history["ErrorMessage"].ShouldBeOfType<string>();
        kept.ShouldContain(number.ToString(CultureInfo.InvariantCulture));

        (await StoredTextsWith(sql)).ShouldBeEmpty();

        // The records an earlier version wrote: the server's text as the message.
        await Execute("UPDATE e SET [Message] = @text FROM ops.ExecutionEvent e JOIN ops.ExecutionItem i ON i.Id = e.ExecutionItemId WHERE i.Id = @run AND e.[Message] = i.ResultMessage;", refused.Message, run);
        await Execute("UPDATE ops.ExecutionItem SET ResultMessage = @text WHERE Id = @run;", refused.Message, run);
        await Execute("UPDATE etl.PipelineExecution SET ErrorMessage = @text WHERE Id = @run;", refused.Message, run);
        await Execute(
            "INSERT INTO sched.ScheduleHistory (Id, Name, ScheduleName, PipelineName, TriggerType, [Status], TriggeredAt, RetryAttempt, ErrorMessage) VALUES (@run, 'fire', 'nightly', 'cells', 'Scheduled', 'Failed', sysdatetimeoffset(), 0, @text);",
            refused.Message, run);
        (await StoredTextsWith(sql)).ShouldNotBeEmpty();

        foreach (var statementOfCleanup in Cleanup)
            await Execute(statementOfCleanup, refused.Message, run);

        (await StoredTextsWith(sql)).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunWhosePipelineCannotBeReadKeepsTheCodeAndNotTheTextOfTheStore()
    {
        fixture.RequireDatabase();
        var host = await PipelineRunHostRig.Create(
            fixture, Guid.NewGuid(), pipelineRead: Failure.From(new GenericMessage(MessageSeverity.Error, $"the store refused {Cell}", "STORE-71000")));
        var tenant = Guid.NewGuid();
        var fireTime = DateTimeOffset.UtcNow;
        var accepted = await host.Accept(new PipelineFireKey(tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime));
        accepted.HasSucceeded(out var taken).ShouldBeTrue(accepted.CurrentMessage);

        await host.Run(taken.Run, tenant, new PipelineRunWork()).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        var history = (await fixture.Rows("SELECT Status, ErrorMessage FROM etl.PipelineExecution WHERE Id = @run", ("@run", taken.Run))).ShouldHaveSingleItem();
        history["Status"].ShouldBe("Failed");
        var kept = history["ErrorMessage"].ShouldBeOfType<string>();
        kept.ShouldEndWith("(STORE-71000)");
        kept.ShouldNotContain(Marker);
    }

    // The texts of the history, item, event and fire records that hold the marker or the statement.
    private async Task<IReadOnlyList<string>> StoredTextsWith(string sql)
    {
        var stored = new List<string>();
        foreach (var records in new[] { "etl.PipelineExecution", "ops.ExecutionItem", "ops.ExecutionEvent", "sched.ScheduleHistory" })
        {
            foreach (var row in await fixture.Rows($"SELECT * FROM {records}"))
                stored.AddRange(row.Where(column => column.Value is string).Select(column => $"{records}.{column.Key}: {column.Value}"));
        }

        return [.. stored.Where(text => text.Contains(Marker, StringComparison.Ordinal) || text.Contains(sql, StringComparison.Ordinal))];
    }

    private async Task Execute(string statement, string text, Guid run)
    {
        await using var connection = await fixture.Open();
        await using var command = new SqlCommand(statement, connection);
        command.Parameters.AddWithValue("@text", text);
        command.Parameters.AddWithValue("@run", run);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<SqlException> Refusal(string table, string sql)
    {
        await using var connection = await fixture.Open();
        await using (var make = new SqlCommand($"CREATE TABLE {table} (Source nvarchar(50) NOT NULL, Short nvarchar(10) NULL); INSERT INTO {table} (Source) VALUES (@cell);", connection))
        {
            make.Parameters.AddWithValue("@cell", Cell);
            await make.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var command = new SqlCommand(sql, connection);
        return await Should.ThrowAsync<SqlException>(async () =>
        {
            await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
            }
        });
    }
}
