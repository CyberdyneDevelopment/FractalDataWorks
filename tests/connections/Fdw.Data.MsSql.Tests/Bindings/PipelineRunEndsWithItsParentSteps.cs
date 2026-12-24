using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Data.SqlClient;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of PipelineRunEndsWithItsParent.feature (FDW-10509).</summary>
[Binding]
internal sealed class PipelineRunEndsWithItsParentSteps(IUnitTestRuntimeProvider runtime)
{
    private static PipelineRunDatabaseFixture? _database;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _hostId = Guid.NewGuid();
    private bool _isStoreDeclared;
    private PipelineRunHostRig? _host;
    private Guid _running;
    private Guid _waiting;

    private static PipelineRunDatabaseFixture Database => _database.ShouldNotBeNull();

    private PipelineRunHostRig Host => _host.ShouldNotBeNull();

    [BeforeFeature("FDW-10509")]
    public static async Task CreateTheDatabase()
    {
        _database = new PipelineRunDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10509")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10509")]
    public void RequireTheServer()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
    }

    [Given("a running {word} run, and a waiting run it started, in a {word} store")]
    public async Task ARunningRunAndAWaitingRun(string mode, string store)
    {
        _isStoreDeclared = store switch
        {
            "stored" => false,
            "declared" => true,
            _ => throw new ArgumentOutOfRangeException(nameof(store), store, "The store is stored or declared."),
        };
        var runMode = mode switch
        {
            "queued" => "Queued",
            "at-once" => "AtOnce",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The run is queued or at-once."),
        };
        _host = await NewHost();
        var fireTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        var accepted = await Host.Accept(new PipelineFireKey(_tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime), runMode);
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        _running = accepted.Value.Run;
        (await Host.AskToRun(_running, _tenant)).Starts.ShouldBeTrue();
        var child = await Host.AcceptUnder(_running, _tenant);
        child.IsSuccess.ShouldBeTrue(child.CurrentMessage);
        _waiting = child.Value;
    }

    [Given("a waiting run an earlier version ended in its record only")]
    public async Task AnEarlierVersionEndedTheRecordOnly()
    {
        await ARunningRunAndAWaitingRun("queued", "stored");
        await using var connection = await Database.Open();
        await using var end = new SqlCommand(
            """
            UPDATE ops.ExecutionItem SET State = 'Cancelled', CompletedAt = SYSDATETIMEOFFSET(), ResultCode = 'Cancelled', ResultMessage = 'Execution was cancelled' WHERE TenantId = @tenant;
            UPDATE etl.PipelineExecution SET Status = 'Cancelled', CompletedAt = SYSDATETIMEOFFSET() WHERE Id = @running;
            DELETE FROM etl.PipelineRunRequest WHERE ExecutionId = @running;
            """,
            connection);
        end.Parameters.AddWithValue("@tenant", _tenant);
        end.Parameters.AddWithValue("@running", _running);
        await end.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [When("the running run is cancelled")]
    public Task TheRunIsCancelled() => Host.Stop(_running, _tenant, PipelineRunOutcomes.Cancelled, "Execution was cancelled");

    [When("the running run times out")]
    public Task TheRunTimesOut() => Host.Stop(_running, _tenant, PipelineRunOutcomes.TimedOut, "The run exceeded the 60 second timeout");

    [When("the host of the running run stops")]
    public Task TheHostStops() => Host.StopWithHost(_running, _tenant);

    [When("the running run is cancelled and its host stops at step {int} of ending the waiting run")]
    public async Task TheHostStopsAtStep(int step)
    {
        var hasStopped = false;
        Host.Gateway.OnUnitStep = reached =>
        {
            hasStopped |= reached == step;
            return hasStopped ? throw new InvalidOperationException("The host stopped.") : Task.CompletedTask;
        };

        // The store may pass the stop on or answer it as a failure.
        _ = await Record.ExceptionAsync(TheRunIsCancelled);
        hasStopped.ShouldBeTrue();
    }

    [When("the next host starts")]
    public async Task TheNextHostStarts() => _ = await (await NewHost()).TakeUpStoredRuns();

    [Then("the running run's record is {string}")]
    public async Task TheRunningRunsRecordIs(string state) => (await Item(_running))["State"].ShouldBe(state);

    [Then("the waiting run does not start")]
    public async Task TheWaitingRunDoesNotStart() => (await Host.AskToRun(_waiting, _tenant)).Starts.ShouldBeFalse();

    [Then("the waiting run is Cancelled in its record and in the run history")]
    public async Task TheWaitingRunIsCancelled()
    {
        var item = await Item(_waiting);
        item["State"].ShouldBe("Cancelled");
        item["CompletedAt"].ShouldBeOfType<DateTimeOffset>();
        var row = await Row(_waiting);
        row["Status"].ShouldBe("Cancelled");
        row["CompletedAt"].ShouldBeOfType<DateTimeOffset>();
        row["ErrorMessage"].ShouldBeOfType<string>().ShouldNotBeEmpty();
    }

    [Then("the waiting run's reason is that the running run ended as {string}")]
    public async Task TheReasonIsTheRunningRun(string state)
    {
        var reason = (await Item(_waiting))["ResultMessage"].ShouldBeOfType<string>();
        reason.ShouldContain($"{_running}");
        reason.ShouldContain($"ended as {state}");
        (await Row(_waiting))["ErrorMessage"].ShouldBe(reason);
    }

    [Then("the waiting run has no stored request")]
    public async Task TheWaitingRunHasNoRequest() => (await Requests()).ShouldBeEmpty();

    [Then("the waiting run and its request are stored as they were")]
    public async Task TheWaitingRunIsStoredAsItWas()
    {
        (await Item(_waiting))["State"].ShouldBe("Scheduled");
        (await Row(_waiting))["Status"].ShouldBe("Scheduled");
        (await Requests()).Count.ShouldBe(1);
    }

    private static async Task<Dictionary<string, object?>> Item(Guid run)
        => (await Database.Rows("SELECT State, CompletedAt, ResultMessage FROM ops.ExecutionItem WHERE Id = @run", ("@run", run))).ShouldHaveSingleItem();

    private static async Task<Dictionary<string, object?>> Row(Guid run)
        => (await Database.Rows("SELECT Status, CompletedAt, ErrorMessage FROM etl.PipelineExecution WHERE Id = @run", ("@run", run))).ShouldHaveSingleItem();

    private Task<List<Dictionary<string, object?>>> Requests() => Database.Rows("SELECT ExecutionId FROM etl.PipelineRunRequest WHERE ExecutionId = @run", ("@run", _waiting));

    private Task<PipelineRunHostRig> NewHost() => PipelineRunHostRig.Create(Database, _hostId, isStoreDeclared: _isStoreDeclared);
}
