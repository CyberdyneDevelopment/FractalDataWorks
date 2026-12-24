using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Services.Etl.Abstractions.Execution;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of PipelineRunReplacedOnce.feature (FDW-10398).</summary>
[Binding]
internal sealed class PipelineRunReplacedOnceSteps(IUnitTestRuntimeProvider runtime)
{
    private static readonly TimeSpan MeetingTime = TimeSpan.FromSeconds(30);

    private static PipelineRunDatabaseFixture? _database;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _hostId = Guid.NewGuid();
    private bool _isStoreDeclared;
    private Guid _old;
    private Guid _child;
    private Guid[][] _taken = [];

    private static PipelineRunDatabaseFixture Database => _database.ShouldNotBeNull();

    [BeforeFeature("FDW-10398")]
    public static async Task CreateTheDatabase()
    {
        _database = new PipelineRunDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10398")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10398")]
    public void RequireTheServer()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
    }

    [Given("a run that was running, and one it had started, when their host stopped, in a {word} store")]
    public async Task ARunThatWasRunning(string store)
    {
        _isStoreDeclared = store switch
        {
            "stored" => false,
            "declared" => true,
            _ => throw new ArgumentOutOfRangeException(nameof(store), store, "The store is stored or declared."),
        };
        var host = await NewHost();
        var fireTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        var accepted = await host.Accept(new PipelineFireKey(_tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime));
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        _old = accepted.Value.Run;
        (await host.AskToRun(_old, _tenant)).Starts.ShouldBeTrue();
        var child = await host.AcceptUnder(_old, _tenant);
        child.IsSuccess.ShouldBeTrue(child.CurrentMessage);
        _child = child.Value;
    }

    [When("the next host stops at step {int} of replacing the run")]
    public async Task TheNextHostStopsAtStep(int step)
    {
        var host = await NewHost();
        var hasStopped = false;
        host.Gateway.OnUnitStep = reached =>
        {
            hasStopped = reached == step;
            return hasStopped ? throw new InvalidOperationException("The host stopped.") : Task.CompletedTask;
        };

        // The store may pass the stop on or answer it as a failure.
        IReadOnlyList<Guid> taken = [];
        _ = await Record.ExceptionAsync(async () => taken = await host.TakeUpStoredRuns());
        taken.ShouldBeEmpty();
        hasStopped.ShouldBeTrue();
    }

    [When("the next host replaces the run in {int} steps and stops")]
    public async Task TheNextHostReplacesTheRun(int steps)
    {
        var host = await NewHost();
        var last = 0;
        host.Gateway.OnUnitStep = reached =>
        {
            last = reached;
            return Task.CompletedTask;
        };
        (await host.TakeUpStoredRuns()).Count.ShouldBe(1);
        last.ShouldBe(steps);
    }

    [When("another host takes up the runs")]
    public async Task AnotherHostTakesUpTheRuns() => _taken = [[.. await (await NewHost()).TakeUpStoredRuns()]];

    [When("two hosts replace the run at the same moment")]
    public async Task TwoHostsReplaceTheRun()
    {
        var hosts = new[] { await NewHost(), await NewHost() };
        var ready = hosts.Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        for (var i = 0; i < hosts.Length; i++)
        {
            var own = ready[i];
            hosts[i].Gateway.OnUnitStep = async step =>
            {
                if (step != 1)
                    return;

                own.TrySetResult();
                await Task.WhenAll(ready.Select(host => host.Task)).WaitAsync(MeetingTime, TestContext.Current.CancellationToken);
            };
        }

        _taken = [.. (await Task.WhenAll(hosts.Select(host => host.TakeUpStoredRuns()))).Select(taken => taken.ToArray())];
    }

    [Then("the old run and its request are stored as they were, and no new run is")]
    public async Task TheOldRunIsStoredAsItWas()
    {
        (await States()).ShouldBe(new Dictionary<Guid, string> { [_old] = "Triggered", [_child] = "Scheduled" }, ignoreOrder: true);
        (await Metrics()).Keys.ShouldBe([_old, _child], ignoreOrder: true);
        (await Metrics())[_old].ShouldBe("Scheduled");
        var request = (await Requests()).ShouldHaveSingleItem();
        request["ExecutionId"].ShouldBe(_old);
        request["Restarts"].ShouldBe(0);
    }

    [Then("one new run is stored whole and the old runs have ended")]
    public async Task OneNewRunIsStored()
    {
        var run = await NewRun();
        (await States()).ShouldBe(new Dictionary<Guid, string> { [_old] = "Interrupted", [_child] = "Cancelled", [run] = "Scheduled" }, ignoreOrder: true);
        (await Metrics()).ShouldBe(new Dictionary<Guid, string> { [_old] = "Interrupted", [_child] = "Cancelled", [run] = "Scheduled" }, ignoreOrder: true);
        var request = (await Requests()).ShouldHaveSingleItem();
        request["ExecutionId"].ShouldBe(run);
        request["Restarts"].ShouldBe(1);
        request["HostId"].ShouldBe(_hostId);
    }

    [Then("that host has the new run to start, and nothing else")]
    [Then("one of them has the new run to start")]
    public async Task TheNewRunIsTakenOnce() => _taken.SelectMany(taken => taken).ShouldBe([await NewRun()]);

    private async Task<Guid> NewRun() => (await States()).Keys.Except([_old, _child]).ShouldHaveSingleItem();

    private Task<Dictionary<Guid, string>> States() => ById("SELECT Id, State AS Stands FROM ops.ExecutionItem WHERE TenantId = @tenant");

    private Task<Dictionary<Guid, string>> Metrics() => ById("SELECT Id, Status AS Stands FROM etl.PipelineExecution WHERE TenantId = @tenant");

    private async Task<Dictionary<Guid, string>> ById(string sql)
        => (await Database.Rows(sql, ("@tenant", _tenant))).ToDictionary(row => row["Id"].ShouldBeOfType<Guid>(), row => row["Stands"].ShouldBeOfType<string>());

    private Task<List<Dictionary<string, object?>>> Requests()
        => Database.Rows("SELECT ExecutionId, Restarts, HostId FROM etl.PipelineRunRequest WHERE TenantId = @tenant", ("@tenant", _tenant));

    private Task<PipelineRunHostRig> NewHost() => PipelineRunHostRig.Create(Database, _hostId, isStoreDeclared: _isStoreDeclared);
}
