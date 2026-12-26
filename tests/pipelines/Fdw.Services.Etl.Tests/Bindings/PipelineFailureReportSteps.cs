using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Evaluations;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineFailureReports.feature (FDW-3864, FDW-9493, FDW-9496): <see cref="PipelineFailureReporter"/> over a pipeline, the record of its run and the real
/// runner of its PipelineRun evaluations, each built by the real factory and counting the pipeline's run history as the scenario states it.
/// </summary>
[Binding]
internal sealed class PipelineFailureReportSteps
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Run = new("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid PipelineId = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid PolicyId = new("dddddddd-0000-0000-0000-000000000009");
    private static readonly DateTimeOffset Changed = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Changed.AddHours(2);

    private readonly PipelineRunRunner _runner = new();
    private readonly Policies _policies = new();
    private readonly Mock<IExecutionTracker> _tracker = new();
    private GraphPipelineConfiguration? _pipeline;
    private IReadOnlyList<PipelineRunOutcome> _runs = [];
    private IGenericResult? _result;

    public PipelineFailureReportSteps()
    {
        // The record of the run reported: it failed, and its stages recorded nothing, so no figure of what it moved is held.
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Run);
        item.SetupGet(i => i.State).Returns(ExecutionStateTypes.Failed);
        item.SetupGet(i => i.CreatedAt).Returns(Now.AddMinutes(-5));
        item.SetupGet(i => i.StartedAt).Returns(Now.AddMinutes(-4));
        item.SetupGet(i => i.CompletedAt).Returns(Now.AddMinutes(-1));
        _tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        var page = new Mock<IPagedResponse<IExecutionItem>>();
        page.SetupGet(p => p.Items).Returns([]);
        page.SetupGet(p => p.HasNext).Returns(false);
        _tracker
            .Setup(t => t.ListExecutions(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IExecutionItemType?>(), It.IsAny<IExecutionStateType?>(), It.IsAny<string?>(), Run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPagedResponse<IExecutionItem>>.Success(page.Object));
    }

    private sealed class Configurations(GraphPipelineConfiguration pipeline) : IPipelineFailureConfigurations
    {
        public Task<IGenericResult<GraphPipelineConfiguration?>> Read(Guid pipelineId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<GraphPipelineConfiguration?>>(GenericResult<GraphPipelineConfiguration?>.Success(pipeline.Id == pipelineId ? pipeline : null));

        public Task<IGenericResult> Disable(GraphPipelineConfiguration pipeline, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Failure(new GenericMessage("a report never disables a pipeline itself")));
    }

    private sealed class History(IReadOnlyList<PipelineRunOutcome> newestFirst) : IPipelineRunHistory
    {
        public Task<IGenericResult<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyList<PipelineRunOutcome>>>(GenericResult<IReadOnlyList<PipelineRunOutcome>>.Success(tenantId == Tenant ? [.. newestFirst.Skip(skip).Take(take)] : []));
    }

    // The policy every rule of these scenarios fires: a DisablePipeline policy that acts when fired, and fails to when a scenario says so.
    private sealed class Policies : IPolicies
    {
        public bool Fails { get; set; }

        public List<string> Acted { get; } = [];

        public Task<IGenericResult> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            Acted.Add(firing.EvaluationName);
            return Task.FromResult(Fails ? GenericResult.Failure(new GenericMessage("the policy does not exist")) : GenericResult.Success());
        }

        public Task<IGenericResult<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<Policy>.Success(new Policy(policyId, "turn-it-off", PolicyTypes.ByName("DisablePipeline"), PolicyTypes.ByName("DisablePipeline").NewConfiguration())));

        public Task<IGenericResult<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<PolicyHold>>.Success([]));

        public Task<IGenericResult> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Success());
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // Each kind of run the history table states, by its outcome: how it is recorded.
    private static readonly Dictionary<string, Func<DateTimeOffset, string?, Guid?, PipelineRunOutcome>> Outcomes = new(StringComparer.Ordinal)
    {
        ["Failed"] = (at, category, connection) => new(Guid.NewGuid(), at, false, true, category, category is null ? null : "FDW-20000", connection),
        ["TimedOut"] = (at, _, _) => new(Guid.NewGuid(), at, false, false, null, "TimedOut", null, true),
        ["Succeeded"] = (at, _, _) => new(Guid.NewGuid(), at, true, false, null, null, null),
    };

    private static string? Cell(DataTableRow row, string column) => row[column].Length == 0 ? null : row[column];

    private IReadOnlyDictionary<string, object?> Told() => Assert.Single(_runner.Measured).Values;

    [Given("the reported pipeline {string} is enabled")]
    public void TheReportedPipelineIsEnabled(string name) => _pipeline = new GraphPipelineConfiguration { Id = PipelineId, Name = name, IsEnabled = true, ModifyDate = Changed };

    [Given("the reported pipeline {string} is disabled")]
    public void TheReportedPipelineIsDisabled(string name) => _pipeline = new GraphPipelineConfiguration { Id = PipelineId, Name = name, IsEnabled = false, ModifyDate = Changed };

    [Given("the evaluation {string} that counts {string} runs is attached to it")]
    public void AnEvaluationIsAttached(string name, string outcomes) =>
        _ = _runner.Attach(PipelineId, Tenant, name, outcomes.Split(',', StringSplitOptions.TrimEntries), PolicyId, 1, false);

    [Given("the evaluation {string} that states no outcome it counts is attached to it")]
    public void AnEvaluationThatStatesNoOutcomeIsAttached(string name) => _ = _runner.Attach(PipelineId, Tenant, name, [], PolicyId, 1, false);

    // The newest run is the last to start after the change: each row is ten minutes older than the one above it.
    [Given("its runs since its last change, newest first:")]
    public void ItsRuns(DataTable runs) =>
        _runs = [.. runs.Rows.Select((row, index) => Outcomes[row["outcome"]](
            Changed.AddMinutes((runs.Rows.Count - index) * 10), Cell(row, "category"), Cell(row, "connection") is { } connection ? Guid.Parse(connection) : null))];

    [Given("the policy the rules fire fails when it acts")]
    public void ThePolicyFails() => _policies.Fails = true;

    [Given("the evaluations attached to it cannot be read")]
    public void TheEvaluationsCannotBeRead() => _runner.CannotBeRead();

    [When("its run is reported for the tenant")]
    public Task ItsRunIsReported() => Report(Tenant);

    [When("its run is reported with no tenant")]
    public Task ItsRunIsReportedWithNoTenant() => Report(null);

    private async Task Report(Guid? tenant)
    {
        var pipelines = new Configurations(Assert.IsType<GraphPipelineConfiguration>(_pipeline));
        _result = await new PipelineFailureReporter(pipelines, _tracker.Object, _runner.Evaluations(_policies, pipelines, new History(_runs)), new FixedTime(Now))
            .Report(PipelineId, Assert.IsType<GraphPipelineConfiguration>(_pipeline).Name, Run, tenant, null, TestContext.Current.CancellationToken);
    }

    [Then("the report succeeds")]
    public void TheReportSucceeds() => Assert.True(Assert.IsAssignableFrom<IGenericResult>(_result).IsSuccess, _result?.CurrentMessage);

    [Then("the report fails")]
    public void TheReportFails() => Assert.True(Assert.IsAssignableFrom<IGenericResult>(_result).IsFailure);

    [Then("the report fails, stating {string}")]
    public void TheReportFailsStating(string text)
    {
        var result = Assert.IsAssignableFrom<IGenericResult>(_result);
        Assert.True(result.IsFailure);
        Assert.Contains(text, result.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Then("the report judged nothing")]
    public void NothingWasJudged() => Assert.Empty(_runner.Measured);

    [Then("the pipeline and the run were judged once, now")]
    public void ThePipelineWasJudged()
    {
        var judged = Assert.Single(_runner.Measured).Subject;
        Assert.Equal((PipelineId, "Orders", Tenant, (Guid?)Run, Now), (judged.SubjectId, judged.Name, judged.TenantId, judged.RunId, judged.At));
    }

    [Then("the run judged ended {string}, and states no rows transformed and no schedule")]
    public void TheRunJudgedEnded(string outcome)
    {
        var judged = Assert.Single(_runner.Measured).Subject;
        Assert.Equal(outcome, judged.Outcome);
        Assert.Equal((Now.AddMinutes(-5), Now.AddMinutes(-4), Now.AddMinutes(-1)), (judged.QueuedAt, judged.StartedAt, judged.CompletedAt));
        Assert.Null(judged.RecordsTransformed);
        Assert.Equal(string.Empty, judged.ScheduleName);
    }

    [Then("the judging was told {int} failures in a row, the newest category {string} and {int} counted failures")]
    public void TheJudgingWasTold(int inARow, string category, int counted)
    {
        Assert.Equal(inARow, Told()[PipelineRunEvaluator.ConsecutiveFailures]);
        Assert.Equal(category, Told()[PipelineRunEvaluator.LastFailureCategory]);
        var carried = Assert.IsType<string>(Told()[PipelineRunEvaluator.Failures]);
        Assert.Equal(counted, Assert.IsType<List<PipelineRunOutcome>>(JsonSerializer.Deserialize<List<PipelineRunOutcome>>(carried, (JsonSerializerOptions?)null)).Count);
    }

    [Then("the judging was told {int} failures in a row and no category")]
    public void TheJudgingWasToldNoCategory(int inARow)
    {
        Assert.Equal(inARow, Told()[PipelineRunEvaluator.ConsecutiveFailures]);
        Assert.False(Told().ContainsKey(PipelineRunEvaluator.LastFailureCategory));
    }

    [Then("the judging was told the connection {string}")]
    public void TheJudgingWasToldTheConnection(string connection) => Assert.Equal(connection, Told()[PipelineRunEvaluator.LastFailureConnectionId]);

    [Then("the judging was told no connection")]
    public void TheJudgingWasToldNoConnection() => Assert.False(Told().ContainsKey(PipelineRunEvaluator.LastFailureConnectionId));

    [Then("the judgings were told {int} then {int} failures in a row")]
    public void TheJudgingsWereTold(int first, int second) =>
        Assert.Equal(new object?[] { first, second }, _runner.Measured.Select(judged => judged.Values[PipelineRunEvaluator.ConsecutiveFailures]));

    [Then("the policy acted for {string}")]
    public void ThePolicyActedFor(string evaluation) => Assert.Equal([evaluation], _policies.Acted);
}
