using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Evaluations.WaitEvaluationKit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of WaitEvaluationMonitor.feature (FDW-3161, FDW-3975, FDW-9493, FDW-9495): <see cref="WaitEvaluationMonitor"/> over the levels a scenario states and evaluations of
/// the run queue that keep what they were asked and told. Reqnroll disposes the binding at the end of the scenario, and it stops the monitor it built.
/// </summary>
[Binding]
internal sealed class WaitEvaluationMonitorSteps : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid PipelineId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly RecordingRunQueueEvaluations _evaluations = new();
    private IGenericResult<WaitEvaluationConfiguration>? _levels;
    private WaitEvaluationMonitor? _monitor;
    private IGenericResult<PipelineRunStopCheck>? _check;

    /// <inheritdoc />
    public void Dispose() => _monitor?.Dispose();

    private sealed class Levels(IGenericResult<WaitEvaluationConfiguration> result) : IWaitEvaluationSource
    {
        public Task<IGenericResult<WaitEvaluationConfiguration>> Read(CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static IGenericResult<WaitEvaluationConfiguration> Configuration(WaitEvaluationLayer server, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines) =>
        GenericResult<WaitEvaluationConfiguration>.Success(new WaitEvaluationConfiguration(
            server,
            new Dictionary<string, WaitEvaluationLayer>(pipelines, StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, WaitEvaluationLayer>(StringComparer.OrdinalIgnoreCase) { ["Nightly"] = Layer("Schedule:Nightly", "Inherit") }));

    private static PipelineRunQueueSnapshot Waiting(string pipeline, int count) => new(
        [],
        [.. Enumerable.Range(0, count).Select(_ => new PipelineRunQueueEntry(new PipelineRunIdentity(Guid.NewGuid(), PipelineId, pipeline, Tenant), DateTimeOffset.UnixEpoch, null, null))]);

    private WaitEvaluationMonitor Monitor()
    {
        if (_monitor is null)
        {
            _monitor = new WaitEvaluationMonitor(
                new Levels(Assert.IsAssignableFrom<IGenericResult<WaitEvaluationConfiguration>>(_levels)),
                new WaitHoldGate(Scopes(_evaluations), new FixedTime(Now)),
                new WaitEvaluationReporter(Scopes(_evaluations), new FixedTime(Now)),
                NullLogger<WaitEvaluationMonitor>.Instance);
        }

        return _monitor;
    }

    private async Task Check(string pipeline, string? schedule) =>
        _check = await Monitor().Check(
            new PipelineExecutionRequest
            {
                ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = pipeline, TriggerSource = "Api", ScheduleName = schedule, TenantId = Tenant, RunRoles = ["DataWriter"],
            },
            TestContext.Current.CancellationToken);

    private PipelineRunStopCheck Checked()
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        return Assert.IsType<PipelineRunStopCheck>(check.Value);
    }

    [Given("the levels: the server {string}")]
    public void TheServerLevel(string mode) => _levels = Configuration(Layer("Server", mode), new Dictionary<string, WaitEvaluationLayer>(StringComparer.Ordinal));

    [Given("the levels: the server {string}, the pipeline {string} {string}")]
    public void TheLevels(string serverMode, string pipeline, string mode) =>
        _levels = Configuration(Layer("Server", serverMode), new Dictionary<string, WaitEvaluationLayer>(StringComparer.Ordinal) { [pipeline] = Layer($"Pipeline:{pipeline}", mode) });

    [Given("the levels cannot be read: {string}")]
    public void TheLevelsCannotBeRead(string message) => _levels = GenericResult<WaitEvaluationConfiguration>.Failure(new GenericMessage(message));

    [Given("the evaluations hold the rule {int} of {string}")]
    public void TheEvaluationsHold(int rule, string evaluation) =>
        _evaluations.Held.Add(new EvaluationMatch(evaluation, rule, Guid.Parse("44444444-4444-4444-8444-444444444444"), $"Rule {rule} matched"));

    [Given("the monitor is told {int} runs of {string} wait")]
    public void TheMonitorIsTold(int count, string pipeline) => Monitor().WaitingChanged(Waiting(pipeline, count));

    [When("the monitor checks a run of {string}")]
    public Task TheMonitorChecks(string pipeline) => Check(pipeline, null);

    [When("the monitor checks a run of {string} fired by the schedule {string}")]
    public Task TheMonitorChecksAScheduledRun(string pipeline, string schedule) => Check(pipeline, schedule);

    [When("the monitor evaluates {int} waiting runs of {string}")]
    public Task TheMonitorEvaluates(int count, string pipeline) => Monitor().Evaluate(Waiting(pipeline, count), TestContext.Current.CancellationToken);

    [Then("the monitor stops the run under {string}")]
    public void TheMonitorStops(string evaluation) => Assert.Equal((true, evaluation), (Checked().IsStopped, Checked().Evaluation));

    [Then("the monitor takes the run")]
    public void TheMonitorTakes() => Assert.False(Checked().IsStopped);

    [Then("the evaluations were asked about the server, now")]
    public void TheEvaluationsWereAskedAboutTheServer()
    {
        var asked = Assert.Single(_evaluations.Asked);
        Assert.Equal(("Server", "Server", Tenant, Tenant, Now), (asked.Kind.Name, asked.Name, asked.SubjectId, asked.TenantId, asked.At));
    }

    [Then("the evaluations were not asked")]
    public void TheEvaluationsWereNotAsked() => Assert.Empty(_evaluations.Asked);

    [Then("the check fails, saying {string}")]
    public void TheCheckFails(string words)
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsFailure);
        Assert.Contains(words, check.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Then("the waits were reported for the {string} and the {string}")]
    public void TheWaitsWereReported(string first, string second) =>
        Assert.Equal(new[] { first, second }, _evaluations.Judged.Select(report => report.Kind.Name).Order(StringComparer.Ordinal));

    [Then("the server's report says {int} runs wait")]
    public void TheServersReport(int waiting) =>
        Assert.Equal(waiting, Assert.Single(_evaluations.Judged, report => string.Equals(report.Kind.Name, "Server", StringComparison.Ordinal)).WaitingRuns);
}
