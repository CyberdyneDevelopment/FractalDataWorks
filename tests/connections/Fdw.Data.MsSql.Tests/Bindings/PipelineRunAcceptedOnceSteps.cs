using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Data.SqlClient;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of PipelineRunAcceptedOnce.feature (FDW-10331).</summary>
[Binding]
internal sealed class PipelineRunAcceptedOnceSteps(IUnitTestRuntimeProvider runtime)
{
    private const int DeadlockVictim = 1205;

    private static PipelineRunDatabaseFixture? _database;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _hostId = Guid.NewGuid();
    private readonly List<(PipelineFireKey Key, Result<(Guid Run, bool IsNew)>[] Answers)> _rounds = [];
    private PipelineFireKey? _key;
    private PipelineRunHostRig? _host;
    private Guid _stored;
    private Guid _child;
    private bool _hasStopped;
    private Task? _otherWriter;
    private Result<(Guid Run, bool IsNew)>? _repeat;
    private Result<(Guid Run, bool IsNew)>? _refused;
    private Result? _takenBack;
    private PipelineRunGateAnswer[] _starts = [];

    private static PipelineRunDatabaseFixture Database => _database.ShouldNotBeNull();

    private PipelineFireKey Key => _key ??= NewKey();

    private PipelineRunHostRig HostOfTheScenario => _host.ShouldNotBeNull();

    [BeforeFeature("FDW-10331")]
    public static async Task CreateTheDatabase()
    {
        _database = new PipelineRunDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10331")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10331")]
    public void RequireTheServer()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
    }

    [Given("a host that stops as it commits a run")]
    public async Task AHostThatStopsAsItCommits()
    {
        _host = await NewHost();
        _host.Gateway.OnCommitting = () =>
        {
            _hasStopped = true;
            throw new InvalidOperationException("The host stopped.");
        };
    }

    // The other writer holds the events and waits for the item the accept has just inserted, and the accept then waits for the events. The other writer's priority is
    // higher, so SQL Server ends the accept.
    [Given("a host whose first accept meets another writer that holds what it needs and waits for what it holds")]
    public async Task AHostWhoseAcceptMeetsAnotherWriter()
    {
        _host = await NewHost();
        _host.Gateway.OnUnitStep = async _ =>
        {
            if (_otherWriter is not null || _host.Gateway.Statements is not [.., { } last] || !last.Contains("INSERT INTO [ops].[ExecutionItem]", StringComparison.Ordinal))
                return;

            var connection = await Database.Open();
            await Send(connection, "SET DEADLOCK_PRIORITY HIGH; BEGIN TRANSACTION; SELECT TOP (0) Id FROM ops.ExecutionEvent WITH (TABLOCKX, HOLDLOCK);");
            _otherWriter = Finish(connection);
        };
    }

    [Given("the fire's run is stored and its host has stopped")]
    public Task TheRunIsStored() => StoreOn(null);

    [Given("the fire's run started another run and its host has stopped")]
    public async Task TheRunStartedAnother()
    {
        await StoreOn(null);
        var child = await (await NewHost()).AcceptUnder(_stored, _tenant);
        _child = child.ShouldHaveSucceeded();
    }

    [Given("the copy on slot {string} stored the fire's run and stopped")]
    public Task TheCopyStoredTheRun(string slot) => StoreOn(slot);

    [Given("another host has started the run")]
    public async Task AnotherHostHasStartedTheRun() => (await (await NewHost()).AskToRun(_stored, _tenant)).Starts.ShouldBeTrue();

    [Given("an earlier version claimed the fire's key and stored no run")]
    public async Task AnEarlierVersionClaimedTheKey()
    {
        await using var connection = await Database.Open();
        await using var insert = new SqlCommand("INSERT INTO etl.PipelineTriggerKey (Id, TenantId, KeyText, FireTime) VALUES (NEWID(), @tenant, @key, @fire)", connection);
        insert.Parameters.AddWithValue("@tenant", _tenant);
        insert.Parameters.AddWithValue("@key", Key.Text);
        insert.Parameters.AddWithValue("@fire", Key.FireTime);
        await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [When("that host accepts the fire")]
    public async Task ThatHostAccepts()
    {
        // The write may pass the stop on or answer it as a failure.
        Result<(Guid Run, bool IsNew)>? answer = null;
        var stopped = await Record.ExceptionAsync(async () => answer = await HostOfTheScenario.Accept(Key));
        _hasStopped.ShouldBeTrue(answer?.CurrentMessage);
        (stopped is not null || answer is { IsSuccess: false }).ShouldBeTrue("the run was accepted");
    }

    [When("that host's accept is the deadlock victim")]
    public async Task ThatHostsAcceptIsTheVictim()
    {
        _repeat = await HostOfTheScenario.Accept(Key);
        await _otherWriter.ShouldNotBeNull();
        HostOfTheScenario.Gateway.Errors.ShouldBe([DeadlockVictim]);
    }

    [When("that host stores a run the fire's run started")]
    public async Task ThatHostStoresARunUnderIt()
    {
        Result<Guid>? answer = null;
        var stopped = await Record.ExceptionAsync(async () => answer = await HostOfTheScenario.AcceptUnder(_stored, _tenant));
        _hasStopped.ShouldBeTrue(answer?.CurrentMessage);
        (stopped is not null || answer is { IsSuccess: false }).ShouldBeTrue("the run was accepted");
    }

    [When("a host accepts the fire for a caller of another tenant")]
    public async Task AHostAcceptsForAnotherTenant() => _refused = await (await NewHost()).AcceptAs(PipelineRunHostRig.FireOf(Guid.NewGuid()), Key);

    [When("a host accepts the fire for no caller")]
    public async Task AHostAcceptsForNoCaller() => _refused = await (await NewHost()).AcceptAs(null, Key);

    [When("the fire is repeated on another host")]
    public async Task TheFireIsRepeated() => _repeat = await (await NewHost()).Fire(Key);

    [When("another host starts the stored runs")]
    public async Task AnotherHostStartsTheStoredRuns()
    {
        _host = await NewHost();
        await _host.StartStoredRuns(TimeSpan.Zero);
    }

    [When("that host starts the stored runs again")]
    public Task ThatHostStartsThemAgain() => HostOfTheScenario.StartStoredRuns(TimeSpan.Zero);

    [When("the copy on slot {string}, live for {int} seconds of the 300 set, starts the stored runs")]
    public async Task TheCopyStartsTheStoredRuns(string slot, int seconds)
    {
        _host = await NewHost(slot);
        await _host.StartStoredRuns(TimeSpan.FromSeconds(seconds));
    }

    [When("two hosts accept each of {int} fires at the same moment")]
    public async Task TwoHostsAcceptAtTheSameMoment(int fires)
    {
        var first = await NewHost();
        var second = await NewHost();
        for (var round = 0; round < fires; round++)
        {
            var key = NewKey();
            _rounds.Add((key, await Task.WhenAll(first.Accept(key), second.Accept(key))));
        }
    }

    [When("two hosts start the run at the same moment")]
    public async Task TwoHostsStartTheRun()
    {
        var first = await NewHost();
        var second = await NewHost();
        _starts = await Task.WhenAll(first.AskToRun(_stored, _tenant), second.AskToRun(_stored, _tenant));
    }

    [When("another host takes the run back")]
    public async Task AnotherHostTakesTheRunBack() => _takenBack = await (await NewHost()).TakeBack(_stored, _tenant);

    [Then("the fire is refused because the caller does not act in its tenant")]
    public void TheFireIsRefused()
    {
        var refused = _refused.ShouldNotBeNull();
        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("not a tenant the caller acts in");
    }

    [Then("nothing of the fire is stored")]
    public async Task NothingIsStored()
    {
        (await Keys(Key)).ShouldBeEmpty();
        (await Database.Rows("SELECT Id FROM ops.ExecutionItem WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldBeEmpty();
        (await Database.Rows("SELECT Id FROM etl.PipelineExecution WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldBeEmpty();
        (await Database.Rows("SELECT Id FROM etl.PipelineRunRequest WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldBeEmpty();
    }

    [Then("one whole run of the fire is stored")]
    public async Task OneWholeRunIsStored()
    {
        _ = Answered(_repeat);
        await WholeRun(Key);
        (await Database.Rows("SELECT Id FROM ops.ExecutionItem WHERE TenantId = @tenant", ("@tenant", _tenant))).Count.ShouldBe(1);
    }

    [Then("the fire's run is the only run stored")]
    public async Task TheFiresRunIsTheOnlyRun()
    {
        (await Database.Rows("SELECT Id FROM ops.ExecutionItem WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldHaveSingleItem()["Id"].ShouldBe(_stored);
        (await Database.Rows("SELECT Id FROM etl.PipelineExecution WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldHaveSingleItem()["Id"].ShouldBe(_stored);
        (await Database.Rows("SELECT ExecutionId FROM etl.PipelineRunRequest WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldHaveSingleItem()["ExecutionId"].ShouldBe(_stored);
    }

    [Then("that host queued the run the fire's run started once")]
    public void ThatHostQueuedTheChildOnce() => HostOfTheScenario.Queued().ShouldBe([_child]);

    [Then("the repeat answers the stored run")]
    public void TheRepeatAnswersTheStoredRun() => Answered(_repeat).ShouldBe((_stored, false));

    [Then("the repeat stores a new run")]
    public async Task TheRepeatStoresANewRun()
    {
        var (run, isNew) = Answered(_repeat);
        isNew.ShouldBeTrue();
        run.ShouldNotBe(_stored);
        (await WholeRun(Key)).ShouldBe(run);
    }

    [Then("the repeat is refused because the fire is in progress")]
    public void TheRepeatIsRefused()
    {
        var repeat = _repeat.ShouldNotBeNull();
        repeat.IsFailure.ShouldBeTrue();
        repeat.CurrentMessage.ShouldNotBeNull().ShouldContain("has not made its run yet");
    }

    [Then("that host queued the run once")]
    public void ThatHostQueuedTheRunOnce() => HostOfTheScenario.Queued().ShouldBe([_stored]);

    [Then("the copy on slot {string} queued {int} runs and the run states slot {string}")]
    public async Task TheCopyQueued(string copy, int runs, string slot)
    {
        HostOfTheScenario.Queued().Count.ShouldBe(runs, $"slot {copy}");
        (await RunRow(_stored))["ExecutingSlot"].ShouldBe(slot);
    }

    [Then("each fire has one whole run and both hosts answer it")]
    public async Task EachFireHasOneRun()
    {
        foreach (var (key, answers) in _rounds)
        {
            var answered = answers.Select(answer => Answered(answer).Run).ToList();
            var run = await WholeRun(key);
            answered.ShouldAllBe(given => given == run);
            answers.Count(answer => Answered(answer).IsNew).ShouldBe(1);
        }

        (await Database.Rows("SELECT Id FROM ops.ExecutionItem WHERE TenantId = @tenant", ("@tenant", _tenant))).Count.ShouldBe(_rounds.Count);
    }

    [Then("one of them runs it")]
    public void OneOfThemRunsIt() => _starts.Count(answer => answer.Starts).ShouldBe(1);

    [Then("the fire has no key and no stored request, and its run ended as {string}")]
    public async Task TheRunIsTakenBack(string state)
    {
        var takenBack = _takenBack.ShouldNotBeNull();
        takenBack.IsSuccess.ShouldBeTrue(takenBack.CurrentMessage);
        (await Keys(Key)).ShouldBeEmpty();
        (await Requests(_stored)).ShouldBeEmpty();
        (await RunRow(_stored))["Status"].ShouldBe(state);
        (await Item(_stored))["State"].ShouldBe(state);
    }

    [Then("the run is not taken back")]
    public async Task TheRunIsNotTakenBack()
    {
        var takenBack = _takenBack.ShouldNotBeNull();
        takenBack.IsFailure.ShouldBeTrue();
        takenBack.CurrentMessage.ShouldNotBeNull().ShouldContain("no longer waiting to start");
        (await WholeRun(Key)).ShouldBe(_stored);
        (await Item(_stored))["State"].ShouldBe("Triggered");
    }

    private static async Task Finish(SqlConnection connection)
    {
        await using (connection)
            await Send(connection, "SELECT Id FROM ops.ExecutionItem WITH (UPDLOCK, HOLDLOCK); ROLLBACK TRANSACTION;");
    }

    private static async Task Send(SqlConnection connection, string statement)
    {
        await using var command = new SqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static (Guid Run, bool IsNew) Answered(Result<(Guid Run, bool IsNew)>? answer)
    {
        return answer.ShouldNotBeNull().ShouldHaveSucceeded();
    }

    private static Task<List<Dictionary<string, object?>>> Keys(PipelineFireKey key)
        => Database.Rows("SELECT ExecutionId FROM etl.PipelineTriggerKey WHERE TenantId = @tenant AND KeyText = @key", ("@tenant", key.TenantId), ("@key", key.Text));

    private static Task<List<Dictionary<string, object?>>> Requests(Guid run)
        => Database.Rows("SELECT HostId FROM etl.PipelineRunRequest WHERE ExecutionId = @run", ("@run", run));

    private static async Task<Dictionary<string, object?>> RunRow(Guid run)
        => (await Database.Rows("SELECT Status, ExecutingSlot FROM etl.PipelineExecution WHERE Id = @run", ("@run", run))).ShouldHaveSingleItem();

    private static async Task<Dictionary<string, object?>> Item(Guid run)
        => (await Database.Rows("SELECT State FROM ops.ExecutionItem WHERE Id = @run", ("@run", run))).ShouldHaveSingleItem();

    private PipelineFireKey NewKey()
    {
        var fireTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        return new PipelineFireKey(_tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime);
    }

    private Task<PipelineRunHostRig> NewHost(string? slot = null) => PipelineRunHostRig.Create(Database, _hostId, slot);

    private async Task StoreOn(string? slot)
    {
        var (run, isNew) = Answered(await (await NewHost(slot)).Fire(Key));
        isNew.ShouldBeTrue();
        _stored = run;
    }

    private async Task<Guid> WholeRun(PipelineFireKey key)
    {
        var run = (await Keys(key)).ShouldHaveSingleItem()["ExecutionId"].ShouldBeOfType<Guid>();
        _ = await Item(run);
        _ = await RunRow(run);
        (await Requests(run)).ShouldHaveSingleItem()["HostId"].ShouldBe(_hostId);
        return run;
    }
}
