using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Services.Etl.Abstractions.Execution;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of PipelineRunStopsWithItsParent.feature (FDW-10512).</summary>
[Binding]
[Scope(Tag = "FDW-10512")]
internal sealed class PipelineRunStopsWithItsParentSteps(IUnitTestRuntimeProvider runtime)
{
    private static PipelineRunDatabaseFixture? _database;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _hostId = Guid.NewGuid();
    private readonly Dictionary<string, Run> _runs = new(StringComparer.Ordinal);
    private PipelineRunHostRig? _host;
    private int _childStopWait = 300;
    private IReadOnlyList<Guid> _started = [];

    private static PipelineRunDatabaseFixture Database => _database.ShouldNotBeNull();

    private PipelineRunHostRig Host => _host.ShouldNotBeNull();

    [BeforeFeature("FDW-10512")]
    public static async Task CreateTheDatabase()
    {
        _database = new PipelineRunDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10512")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10512")]
    public void RequireTheServer()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
    }

    [Given("a stopped run waits {int} seconds for the runs it started")]
    public void AStoppedRunWaits(int seconds) => _childStopWait = seconds;

    [Given("the time a stopped run waits for the runs it started is not set")]
    public void TheWaitIsNotSet() => _childStopWait = 0;

    [Given("run {string} is running")]
    public Task ARunIsRunning(string name) => StartFired(name, "Queued");

    [Given("run {string}, carried out at once, is running")]
    public Task ARunAtOnceIsRunning(string name) => StartFired(name, "AtOnce");

    [Given("run {string}, started by run {string}, is running")]
    public async Task AStartedRunIsRunning(string name, string parent)
    {
        await AStartedRunIsWaiting(name, parent);
        await Start(name);
    }

    [Given("run {string}, started by run {string}, is waiting")]
    public Task AStartedRunIsWaiting(string name, string parent) => Accept(name, parent, "Step:report");

    [Given("run {string}, started by an answer to run {string}, is running")]
    public async Task AnAnswerStartedARun(string name, string asking)
    {
        await Accept(name, asking, $"Answer:{Guid.NewGuid():D}");
        await Start(name);
    }

    [When("run {string} is cancelled")]
    public void ARunIsCancelled(string name)
    {
        Host.Cancel(_runs[name].Id);
        _runs[name].Work.End("stops");
    }

    [When("run {string} times out")]
    public void ARunTimesOut(string name)
    {
        Host.TimeOut(_runs[name].Id);
        _runs[name].Work.End("stops");
    }

    [When("run {string} times out, and does not react")]
    public void ARunTimesOutAndDoesNotReact(string name) => Host.TimeOut(_runs[name].Id);

    [When("run {string} is stopped by an evaluation, and does not react")]
    public void ARunIsStoppedByAnEvaluation(string name) => Host.StopForEvaluation(_runs[name].Id, "Too many rows were rejected");

    [When("run {string} is cancelled, and does not react")]
    public void ARunIsCancelledAndDoesNotReact(string name) => Host.Cancel(_runs[name].Id);

    [When("run {string} is cancelled through the API, and does not react")]
    public Task ARunIsCancelledThroughTheApi(string name) => Host.CancelThroughTheApi(_runs[name].Id, _tenant);

    [When("run {string} is cancelled, and run {string} starts while it is being ended")]
    public void ARunStartsWhileItIsBeingEnded(string name, string child)
    {
        Host.Gateway.OnUnitStep = async _ =>
        {
            Host.Gateway.OnUnitStep = null;
            await Start(child);
        };
        ARunIsCancelled(name);
    }

    [When("the host stops")]
    public void TheHostStops() => Host.StopHost();

    [When("the work of run {string} {word}")]
    public void TheWorkEnds(string name, string end) => _runs[name].Work.End(end);

    [When("the next host starts")]
    public async Task TheNextHostStarts()
    {
        foreach (var run in _runs.Values)
            await InTime(run, run.IsOver());

        _started = await (await NewHost()).TakeUpStoredRuns();
    }

    [When("the host is lost and the next host starts")]
    public async Task TheHostIsLost() => _started = await (await NewHost()).TakeUpStoredRuns();

    [When("the next host ends run {string}, carried out at once")]
    public async Task TheNextHostEndsARun(string name) => await (await NewHost()).EndAtOnceRun(_runs[name].Id, _tenant);

    [Then("run {string} is told to stop")]
    public Task ARunIsToldToStop(string name) => InTime(_runs[name], _runs[name].Work.IsToldToStop());

    [Then("run {string} is not told to stop")]
    public void ARunIsNotToldToStop(string name) => _runs[name].Work.WasToldToStop.ShouldBeFalse();

    [Then("run {string} is open in its record and in the run history")]
    public async Task ARunIsOpen(string name)
    {
        var item = await Item(name);
        item["State"].ShouldBe("Running");
        item["CompletedAt"].ShouldBeNull();
        var row = await Row(name);
        row["Status"].ShouldBe("Running");
        row["CompletedAt"].ShouldBeNull();
    }

    [Then("the record of run {string} has its stop {string}")]
    public async Task TheRecordHasItsStop(string name, string code)
    {
        await ARunIsToldToStop(name);
        var patience = Stopwatch.StartNew();
        var stops = await Stops(name);
        while (stops.Count == 0 && patience.Elapsed < TimeSpan.FromSeconds(60))
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            stops = await Stops(name);
        }

        stops.ShouldHaveSingleItem()["Data"].ShouldBeOfType<string>().ShouldContain($"\"{code}\"");
    }

    [Then("run {string} is ended as {string} with the reason {string}")]
    public async Task ARunIsEndedWithTheReason(string name, string state, string reason)
    {
        await ARunHasEnded(name);
        var item = await Item(name);
        item["State"].ShouldBe(state);
        item["ResultMessage"].ShouldBeOfType<string>().ShouldContain(reason);
        var row = await Row(name);
        row["Status"].ShouldBe(state);
        row["ErrorMessage"].ShouldBeOfType<string>().ShouldContain(reason);
    }

    [Then("run {string} ends as {string}")]
    public Task ARunEndsAs(string name, string state) => ARunEndsIn(name, state, state);

    [Then("the record of run {string} is {string} and its run history {string}")]
    public async Task ARunEndsIn(string name, string state, string status)
    {
        await InTime(_runs[name], _runs[name].IsOver());
        await ARunHasEnded(name);
        (await Item(name))["State"].ShouldBe(state);
        (await Row(name))["Status"].ShouldBe(status);
    }

    [Then("run {string} has ended in its record and in the run history")]
    public async Task ARunHasEnded(string name)
    {
        (await Item(name))["CompletedAt"].ShouldBeOfType<DateTimeOffset>();
        (await Row(name))["CompletedAt"].ShouldBeOfType<DateTimeOffset>();
    }

    [Then("run {string} ended before run {string}")]
    public async Task ARunEndedBefore(string name, string later)
        => (await Item(name))["CompletedAt"].ShouldBeOfType<DateTimeOffset>().ShouldBeLessThanOrEqualTo((await Item(later))["CompletedAt"].ShouldBeOfType<DateTimeOffset>());

    [Then("the reason of run {string} is that run {string} ended as {string}")]
    public async Task TheReasonIsTheParent(string name, string parent, string state)
    {
        foreach (var reason in new[] { (await Item(name))["ResultMessage"], (await Row(name))["ErrorMessage"] })
        {
            var text = reason.ShouldBeOfType<string>();
            text.ShouldContain($"its parent run '{_runs[parent].Id}'");
            text.ShouldContain($"ended as {state}");
        }
    }

    [Then("no run has a stored request")]
    public async Task NoRunHasARequest()
        => (await Database.Rows("SELECT ExecutionId FROM etl.PipelineRunRequest WHERE TenantId = @tenant", ("@tenant", _tenant))).ShouldBeEmpty();

    [Then("the record of run {string} is {string}")]
    public async Task TheRecordOfARunIs(string name, string state)
    {
        await InTime(_runs[name], _runs[name].IsOver());
        (await Item(name))["State"].ShouldBe(state);
    }

    [Then("the next host starts two new runs")]
    public void TheNextHostStartsTwoNewRuns() => _started.Except(_runs.Values.Select(run => run.Id)).Count().ShouldBe(2);

    [Then("the next host starts no run")]
    public void TheNextHostStartsNoRun() => _started.ShouldBeEmpty();

    [Then("the next host starts one new run")]
    public void TheNextHostStartsOneNewRun() => _runs.Values.Select(run => run.Id).ShouldNotContain(_started.ShouldHaveSingleItem());

    private async Task StartFired(string name, string runMode)
    {
        _host = await NewHost();
        var fireTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        var accepted = await Host.Accept(new PipelineFireKey(_tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime), runMode);
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        _runs[name] = new Run(accepted.Value.Run, Host);
        await Start(name);
    }

    private async Task Accept(string name, string parent, string triggerSource)
    {
        var accepted = await Host.AcceptUnder(_runs[parent].Id, _tenant, triggerSource);
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        _runs[name] = new Run(accepted.Value, Host);
    }

    private async Task Start(string name)
    {
        var run = _runs[name];
        run.Task = Host.Run(run.Id, _tenant, run.Work);
        var begun = run.Work.HasBegun();
        if (await Task.WhenAny(begun, run.Task) != begun && !run.Work.IsBegun)
        {
            await run.Task;
            Assert.Fail($"Run '{name}' ended before its work began, as {(await Item(name))["State"]}: {(await Item(name))["ResultMessage"]}. {run}");
        }

        await InTime(run, begun);
    }

    private static async Task InTime(Run run, Task awaited)
    {
        try
        {
            await awaited;
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"{exception.Message} {run}", exception);
        }
    }

    private async Task<Dictionary<string, object?>> Item(string name)
        => (await Database.Rows("SELECT State, CompletedAt, ResultMessage FROM ops.ExecutionItem WHERE Id = @run", ("@run", _runs[name].Id))).ShouldHaveSingleItem();

    private async Task<Dictionary<string, object?>> Row(string name)
        => (await Database.Rows("SELECT Status, CompletedAt, ErrorMessage FROM etl.PipelineExecution WHERE Id = @run", ("@run", _runs[name].Id))).ShouldHaveSingleItem();

    private Task<List<Dictionary<string, object?>>> Stops(string name)
        => Database.Rows("SELECT [Data] FROM ops.ExecutionEvent WHERE ExecutionItemId = @run AND EventType = 'run.stopRequested'", ("@run", _runs[name].Id));

    private Task<PipelineRunHostRig> NewHost() => PipelineRunHostRig.Create(Database, _hostId, childStopWait: _childStopWait);

    private sealed class Run(Guid id, PipelineRunHostRig host)
    {
        public Guid Id { get; } = id;

        public PipelineRunWork Work { get; } = new();

        public Task? Task { get; set; }

        public Task IsOver() => Task.ShouldNotBeNull().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        public override string ToString()
            => $"The run's task is {(Task is null ? "not started" : Task.Status.ToString())}. SQL errors: [{string.Join(", ", host.Gateway.Errors)}]. The host made {host.Gateway.Calls}.";
    }
}
