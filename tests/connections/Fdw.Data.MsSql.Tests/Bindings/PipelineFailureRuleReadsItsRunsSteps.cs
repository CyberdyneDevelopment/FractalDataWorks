using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of PipelineFailureRuleReadsItsRuns.feature (FDW-10524).</summary>
[Binding]
[Scope(Tag = "FDW-10524")]
internal sealed class PipelineFailureRuleReadsItsRunsSteps(IUnitTestRuntimeProvider runtime)
{
    private static PipelineRunDatabaseFixture? _database;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _otherTenant = Guid.NewGuid();
    private readonly Guid _connection = Guid.NewGuid();
    private readonly List<Guid> _runs = [];
    private readonly List<Guid> _otherRuns = [];
    private PipelineRunHostRig? _host;
    private IReadOnlyList<PipelineRunOutcome> _outcomes = [];
    private IGenericResult<PipelineDisableEvidence>? _evidence;

    private static PipelineRunDatabaseFixture Database => _database.ShouldNotBeNull();

    private PipelineRunHostRig Host => _host.ShouldNotBeNull();

    [BeforeFeature("FDW-10524")]
    public static async Task CreateTheDatabase()
    {
        _database = new PipelineRunDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10524")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10524")]
    public void RequireTheServer()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
    }

    [Given("a run that failed with the code {string}")]
    public Task ARunFailedWithACode(string code) => Fail(_tenant, _runs, WithCode(code));

    [Given("a run of another tenant's pipeline of the same name that failed with the code {string}")]
    public Task ARunOfAnotherTenantFailed(string code) => Fail(_otherTenant, _otherRuns, WithCode(code));

    [Given("a run that failed with no code")]
    public Task ARunFailedWithNoCode() => Fail(_tenant, _runs, GenericResult<IEtlPipelineExecutionResult>.Failure(new GenericMessage("The work failed.")));

    [Given("the failure rule disabled the pipeline for {string} after the runs")]
    public async Task TheRuleDisabledThePipeline(string reason)
    {
        await TheRuleReadsTheRuns();

        // The caller a called step sets ends with that step.
        Host.ActAsSystemOf(_tenant);
        var written = await Host.DisableRecord().Write(_runs[^1], "nightly-load", _outcomes.Count, reason, _outcomes, TestContext.Current.CancellationToken);
        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
    }

    [When("the failure rule reads the runs")]
    public async Task TheRuleReadsTheRuns()
    {
        _outcomes = await RunsOf(_tenant);
        _outcomes.Select(outcome => outcome.ExecutionId).ShouldBe(Enumerable.Reverse(_runs));
    }

    [When("the record of the disable is read")]
    public async Task TheRecordIsRead()
    {
        Host.ActAsSystemOf(_tenant);
        _evidence = await Host.DisableRecord().Read(_runs[^1], TestContext.Current.CancellationToken);
    }

    [Then("{int} of the runs count as failures")]
    public void TheRunsCount(int count) => PipelineFailureCounter.Count(_outcomes, null, true, false).Count.ShouldBe(count);

    [Then("for the other tenant only its own runs are read")]
    public async Task TheOtherTenantReadsItsOwn()
        => (await RunsOf(_otherTenant)).Select(outcome => outcome.ExecutionId).ShouldBe(Enumerable.Reverse(_otherRuns));

    [Then("the last run is read with the category {string}, the code {string} and its connection")]
    public void TheLastRunHasItsFailure(string category, string code)
        => (_outcomes[0].Category, _outcomes[0].Code, _outcomes[0].ConnectionId).ShouldBe((category, code, _connection));

    [Then("the last run is read with no category, no code and no connection")]
    public void TheLastRunHasNoKind() => (_outcomes[0].Category, _outcomes[0].Code, _outcomes[0].ConnectionId).ShouldBe((null, null, null));

    [Then("it has {int} failures in a row, the reason {string} and the runs, newest first")]
    public void TheRecordHas(int failures, string reason)
    {
        var evidence = _evidence.ShouldNotBeNull();
        evidence.IsSuccess.ShouldBeTrue(evidence.CurrentMessage);
        var record = evidence.Value.ShouldNotBeNull();
        (record.ConsecutiveFailures, record.Reason).ShouldBe((failures, reason));
        record.Failures.ShouldBe(_outcomes);
    }

    [Then("there is no record of a disable")]
    public void ThereIsNoRecord() => _evidence.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    private IGenericResult<IEtlPipelineExecutionResult> WithCode(string code) => ConnectionFailures.RaisedBy<IEtlPipelineExecutionResult>(
        GenericResult<IEtlPipelineExecutionResult>.Failure(new GenericMessage(MessageSeverity.Error, "The work failed.", code)), _connection);

    private async Task<IReadOnlyList<PipelineRunOutcome>> RunsOf(Guid tenant)
    {
        Host.ActAsSystemOf(tenant);
        var page = await Host.History().Page(tenant, "nightly-load", 0, 1000, TestContext.Current.CancellationToken);
        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        return page.Value.ShouldNotBeNull();
    }

    private async Task Fail(Guid tenant, List<Guid> runs, IGenericResult<IEtlPipelineExecutionResult> failure)
    {
        _host ??= await PipelineRunHostRig.Create(Database, Guid.NewGuid());
        var fireTime = DateTimeOffset.UtcNow.AddMinutes(-1);
        var accepted = await Host.Accept(new PipelineFireKey(tenant, $"{Guid.NewGuid():D}:{fireTime:O}", fireTime));
        accepted.IsSuccess.ShouldBeTrue(accepted.CurrentMessage);
        var work = new PipelineRunWork();
        work.FailWith(failure);
        var run = Host.Run(accepted.Value.Run, tenant, work);
        await Host.InTime(run, run.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        runs.Add(accepted.Value.Run);
    }
}
