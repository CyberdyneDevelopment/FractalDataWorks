using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Runs;
using Fdw.Testing.DataTests;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>Runs of saved suites, recorded by the real execution tracker on a real SQL Server.</summary>
public sealed class RealMsSqlDataTestRunTests(DataTestSuiteDatabaseFixture fixture) : IClassFixture<DataTestSuiteDatabaseFixture>
{
    private const string Trigger = DataTestRunHarness.Trigger;

    private readonly DataTestRunHarness _harness = new(fixture);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task RecordsEveryScenarioAndOutlineRowWithItsOutcome()
    {
        var suite = await _harness.Save("""
            Feature: Data sets are there
              Scenario: Orders are there
                Given the data set "Orders"
              Scenario Outline: A data set is there
                Given the data set "<name>"
                Examples:
                  | name   |
                  | Orders |
                  | Quotes |
              Scenario: A step nobody reads
                Given the orders are fine
            """);

        var runs = await _harness.Runs(_ => { });
        var run = await runs.Run(suite, Trigger, TestContext.Current.CancellationToken);

        Succeeds(run);
        run.ShouldHaveSucceeded().State.Name.ShouldBe("Failed");

        // The times come back from the record: every step holds both, and one that ran no executor took no time.
        var report = (await runs.Read(run.ShouldHaveSucceeded().ExecutionId, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
        report.ResultMessage.ShouldNotBeNull().ShouldEndWith("2 of 4 scenarios did not pass");
        (await ResultCode(run.ShouldHaveSucceeded().ExecutionId)).ShouldBe("Failed");
        report.Scenarios[0].StartedAt.ShouldNotBeNull();
        report.Scenarios[0].Steps[0].StartedAt.ShouldNotBeNull();
        report.Scenarios[0].Steps[0].Duration.ShouldNotBeNull();
        report.Scenarios[3].Steps[0].StartedAt.ShouldNotBeNull();
        report.Scenarios[3].Steps[0].Duration.ShouldBe(TimeSpan.Zero);

        var items = await Scenarios(run.ShouldHaveSucceeded().ExecutionId);
        items.Select(item => (string)item["State"]!).ShouldBe(["Completed", "Completed", "Failed", "Failed"]);
        items.Select(item => (string)item["ResultCode"]!).ShouldBe(["Passed", "Passed", "Failed", "Undefined"]);
        ((string)items[2]["ResultMessage"]!).ShouldContain("the data set \"Quotes\"");
        var log = await Events(run.ShouldHaveSucceeded().ExecutionId);
        log.Where(row => (string)row["EventType"]! == "Failed" && row["Message"] is string message && message.Contains("Quotes", StringComparison.Ordinal))
            .ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task ACancelledRunRecordsWhatDidNotRun()
    {
        var suite = await _harness.Save("""
            Feature: Data sets are there
              Scenario: Stopped while it runs
                Given the data set "Orders"
                And the data set "Orders"
              Scenario: Never started
                Given the data set "Orders"
            """);
        var control = new ExecutionRunControl([_harness.Control]);
        var told = new List<Result>();

        var runs = await _harness.Runs(async name =>
        {
            if (told.Count == 0)
            {
                var running = await fixture.Rows(
                    "SELECT Id FROM ops.ExecutionItem WHERE ItemType = 'Test' AND [Name] = @name", ("@name", suite));
                told.Add(control.Cancel((Guid)running.Single()["Id"]!));
            }
        });
        var run = await runs.Run(suite, Trigger, TestContext.Current.CancellationToken);

        Succeeds(run);
        Succeeds(told.ShouldHaveSingleItem());
        run.ShouldHaveSucceeded().State.Name.ShouldBe("Cancelled");
        (await ResultCode(run.ShouldHaveSucceeded().ExecutionId)).ShouldBe("Cancelled");
        (await runs.Read(run.ShouldHaveSucceeded().ExecutionId, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull()
            .ResultMessage.ShouldNotBeNull().ShouldEndWith("0 of 2 scenarios had ended");
        var items = await Scenarios(run.ShouldHaveSucceeded().ExecutionId);
        items.Select(item => (string)item["State"]!).ShouldBe(["Cancelled", "Cancelled"]);
        items.Select(item => (string)item["ResultCode"]!).ShouldBe(["Cancelled", "NotRun"]);
        control.Cancel(run.ShouldHaveSucceeded().ExecutionId).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Behavior")]
    public async Task ARunIsReadWhileAWriteOfItsRecordsIsOpenAndTheReadDoesNotWait()
    {
        var suite = await _harness.Save("""
            Feature: Data sets are there
              Scenario: Orders are there
                Given the data set "Orders"
            """);
        var runs = await _harness.Runs(_ => { });
        var run = await runs.Run(suite, Trigger, TestContext.Current.CancellationToken);
        Succeeds(run);

        // The run's records are held written and uncommitted, as the run host holds a row while it updates it (FDW-9949).
        await using var writer = await fixture.Open();
        await using var transaction = writer.BeginTransaction();
        await using var update = new SqlCommand(
            "UPDATE ops.ExecutionItem SET [State] = 'Running' WHERE Id = @run OR ParentExecutionItemId = @run", writer, transaction);
        update.Parameters.AddWithValue("@run", run.ShouldHaveSucceeded().ExecutionId);
        (await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(2);

        // A read that waits on the open write fails at the server's command timeout: the write stays open until the read ended.
        var read = await runs.Read(run.ShouldHaveSucceeded().ExecutionId, TestContext.Current.CancellationToken);

        Succeeds(read);
        read.ShouldHaveSucceeded().State.Name.ShouldBe(run.ShouldHaveSucceeded().State.Name);
        read.ShouldHaveSucceeded().ResultMessage.ShouldBeNull();
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASuiteThatIsNotSavedMakesNoRun()
    {
        var name = $"nothing-{Guid.CreateVersion7():N}";

        var run = await (await _harness.Runs(_ => { })).Run(name, Trigger, TestContext.Current.CancellationToken);

        run.IsFailure.ShouldBeTrue();
        (await fixture.Rows("SELECT Id FROM ops.ExecutionItem WHERE [Name] = @name", ("@name", name))).ShouldBeEmpty();
    }

    private static void Succeeds(Result result) => DataTestRunHarness.Succeeds(result);

    private static void Succeeds<T>(Result<T> result) => DataTestRunHarness.Succeeds(result);

    private Task<List<Dictionary<string, object?>>> Scenarios(Guid runId)
        => fixture.Rows("SELECT State, ResultCode, ResultMessage FROM ops.ExecutionItem WHERE ParentExecutionItemId = @run ORDER BY RowId", ("@run", runId));

    private async Task<string?> ResultCode(Guid runId)
        => (await fixture.Rows("SELECT ResultCode FROM ops.ExecutionItem WHERE Id = @run", ("@run", runId))).ShouldHaveSingleItem()["ResultCode"] as string;

    private Task<List<Dictionary<string, object?>>> Events(Guid itemId)
        => fixture.Rows("SELECT EventType, [Message] FROM ops.ExecutionEvent WHERE ExecutionItemId = @item ORDER BY SequenceNumber", ("@item", itemId));
}
