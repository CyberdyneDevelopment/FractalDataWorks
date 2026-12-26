using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Execution;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Evaluations;
using Microsoft.Extensions.Logging;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of EvaluationStoresAcrossHosts.feature (FDW-9499, FDW-9548): the real runner of a pipeline's PipelineRun evaluations on each host, with the real
/// <see cref="EvaluationEntryStore"/> and <see cref="EvaluationJudgmentStore"/> of that host over one <see cref="OperationalStore"/> the hosts share.
/// </summary>
[Binding]
internal sealed class EvaluationStoresAcrossHostsSteps
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000009548");
    private static readonly Guid OtherTenant = new("aaaaaaaa-0000-0000-0000-000000009549");
    private static readonly Guid PipelineId = new("cccccccc-0000-0000-0000-000000009548");
    private static readonly Guid PolicyId = new("dddddddd-0000-0000-0000-000000009548");
    private static readonly DateTimeOffset Changed = new(2026, 12, 8, 6, 0, 0, TimeSpan.Zero);

    private readonly PipelineRunRunner _runner = new();
    private readonly OperationalStore _store = new();
    private readonly Policies _policies = new();
    private readonly List<Host> _hosts = [];
    private readonly Dictionary<int, IGenericResult<EvaluationReport>> _judged = [];
    private readonly Dictionary<int, DateTimeOffset> _judgedAt = [];
    private GraphPipelineConfiguration? _pipeline;
    private readonly Dictionary<string, Guid> _evaluations = new(StringComparer.Ordinal);
    private IReadOnlyList<PipelineRunOutcome> _runs = [];
    private DateTimeOffset _now = Changed.AddHours(1);
    private IGenericResult<IReadOnlyList<EvaluationLastJudgment>>? _read;

    // One host: its runner and its stores over the shared store (or none stated), and the lines its stores wrote.
    private sealed record Host(IEvaluations<PipelineRun> Evaluations, EvaluationJudgmentStore Judgments, List<string> Lines);

    private sealed class Configurations(GraphPipelineConfiguration pipeline) : IPipelineFailureConfigurations
    {
        public Task<IGenericResult<GraphPipelineConfiguration?>> Read(Guid pipelineId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<GraphPipelineConfiguration?>>(GenericResult<GraphPipelineConfiguration?>.Success(pipeline));

        public Task<IGenericResult> Disable(GraphPipelineConfiguration pipeline, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Failure(new GenericMessage("a judgment never disables a pipeline itself")));
    }

    private sealed class History(Func<IReadOnlyList<PipelineRunOutcome>> newestFirst) : IPipelineRunHistory
    {
        public Task<IGenericResult<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyList<PipelineRunOutcome>>>(
                GenericResult<IReadOnlyList<PipelineRunOutcome>>.Success([.. newestFirst().Skip(skip).Take(take)]));
    }

    // The policy the rule fires: a DisablePipeline policy that acts when fired, counting each time it acted.
    private sealed class Policies : IPolicies
    {
        public int Acted { get; private set; }

        public Task<IGenericResult> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            Acted++;
            return Task.FromResult(GenericResult.Success());
        }

        public Task<IGenericResult<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<Policy>.Success(
                new Policy(policyId, "turn-it-off", PolicyTypes.ByName("DisablePipeline"), PolicyTypes.ByName("DisablePipeline").NewConfiguration())));

        public Task<IGenericResult<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<PolicyHold>>.Success([]));

        public Task<IGenericResult> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Success());
    }

    // Keeps the name of each line written, for a scenario that asks which line a store wrote.
    private sealed class LineLogger<T>(List<string> lines) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Add(eventId.Name ?? string.Empty);
    }

    // The tenants each reach of the outline reaches.
    private static readonly Dictionary<string, ExecutionTenantScope> Reaches = new(StringComparer.Ordinal)
    {
        ["the pipeline's tenant"] = ExecutionTenantScope.Only(Tenant),
        ["every tenant"] = ExecutionTenantScope.Everything,
        ["another tenant only"] = ExecutionTenantScope.Only(OtherTenant),
        ["every tenant but its own"] = ExecutionTenantScope.EveryBut(Tenant),
    };

    private Host HostNumbered(int number) => _hosts[number - 1];

    private Host NewHost(string? dataStoreName, ExecutionTenantScope reach)
    {
        var lines = new List<string>();
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ExecutionTenantScope>.Success(reach));
        var gateways = _store.Gateways();
        var judgments = new EvaluationJudgmentStore(gateways, dataStoreName, scopes.Object, Mock.Of<IAuthenticationContextAccessor>(), new LineLogger<EvaluationJudgmentStore>(lines));
        var pipeline = Assert.IsType<GraphPipelineConfiguration>(_pipeline);
        return new Host(
            _runner.Evaluations(
                _policies, new Configurations(pipeline), new History(() => _runs),
                new EvaluationEntryStore(gateways, dataStoreName, new LineLogger<EvaluationEntryStore>(lines)), judgments),
            judgments,
            lines);
    }

    [Given("the pipeline {string} whose evaluation {string} fires on entry when {int} runs in a row failed")]
    public void ThePipelineWhoseEvaluationFiresOnEntry(string pipeline, string evaluation, int failures)
    {
        _pipeline = new GraphPipelineConfiguration { Id = PipelineId, Name = pipeline, IsEnabled = true, ModifyDate = Changed };
        _evaluations[evaluation] = _runner.Attach(PipelineId, Tenant, evaluation, ["Failed"], PolicyId, failures, true);
    }

    [Given("two hosts that keep their evaluations in the same operational store")]
    public void TwoHosts()
    {
        _hosts.Add(NewHost(OperationalStore.Name, ExecutionTenantScope.Only(Tenant)));
        _hosts.Add(NewHost(OperationalStore.Name, ExecutionTenantScope.Only(Tenant)));
    }

    [Given("a third host that states no operational store")]
    public void AThirdHostThatStatesNoStore() => _hosts.Add(NewHost(null, ExecutionTenantScope.Only(Tenant)));

    // Each run is ten minutes older than the one above it, all after the pipeline's last change.
    [Given("the pipeline's runs, newest first, are {string}")]
    public void ThePipelinesRuns(string outcomes)
    {
        var stated = outcomes.Split(',', StringSplitOptions.TrimEntries);
        _runs = [.. stated.Select((outcome, index) => new PipelineRunOutcome(
            Guid.NewGuid(), Changed.AddMinutes((stated.Length - index) * 10), string.Equals(outcome, "Succeeded", StringComparison.Ordinal),
            string.Equals(outcome, "Failed", StringComparison.Ordinal), null, null, null))];
    }

    [Given("the store refuses every entry")]
    public void TheStoreRefusesEveryEntry() => _store.RefuseEntries();

    [Given("host 2's next read of the entries is answered as the store stood before host 1's insert")]
    public void TheNextReadMisses() => _store.MissNextEntryRead();

    // Each judgment is a minute after the one before it, so a scenario can tell them apart.
    [Given("host {int} judges the pipeline's run")]
    [When("host {int} judges the pipeline's run")]
    public async Task HostJudges(int number)
    {
        _now = _now.AddMinutes(1);
        _judgedAt[number] = _now;
        var pipeline = Assert.IsType<GraphPipelineConfiguration>(_pipeline);
        _judged[number] = await HostNumbered(number).Evaluations.Judge(
            new PipelineRun(PipelineId, pipeline.Name, Tenant, Guid.NewGuid(), _now, "Failed", null, null, _now, null, null, null, null, null, string.Empty),
            TestContext.Current.CancellationToken);
    }

    [When("a caller who reaches {string} reads the last judgments of the pipeline")]
    public async Task ACallerReads(string reach) =>
        _read = await NewHost(OperationalStore.Name, Reaches[reach]).Judgments.Of("Pipeline", PipelineId, TestContext.Current.CancellationToken);

    [Then("the policy acted {int} time(s)")]
    public void ThePolicyActed(int times) => Assert.Equal(times, _policies.Acted);

    [Then("host {int} wrote the line {string}")]
    public void HostWroteTheLine(int number, string line) => Assert.Contains(line, HostNumbered(number).Lines);

    [Then("host {int}'s judgment failed with the line {string}")]
    public void HostsJudgmentFailed(int number, string line)
    {
        Assert.True(_judged[number].IsFailure);
        Assert.Contains(line, HostNumbered(number).Lines);
    }

    [Then("the store holds {int} open and {int} left entries of {string}")]
    public void TheStoreHoldsEntries(int open, int left, string evaluation)
    {
        var entries = _store.Entries.Where(entry => entry.EvaluationId == _evaluations[evaluation]).ToList();
        Assert.Equal((open, left), (entries.Count(entry => entry.LeftAt is null), entries.Count(entry => entry.LeftAt is not null)));
    }

    [Then("the store holds {int} judgment of {string} on the pipeline")]
    public void TheStoreHoldsJudgments(int count, string evaluation) =>
        Assert.Equal(count, _store.Judgments.Count(row => row.EvaluationId == _evaluations[evaluation] && row.SubjectId == PipelineId && row.TenantId == Tenant));

    [Then("its judgment reads {string} at host {int}'s judgment, last fired by the policy {string} at host {int}'s judgment")]
    public void ItReads(string outcome, int judgedBy, string policy, int firedBy)
    {
        var row = Assert.Single(_store.Judgments);
        Assert.Equal((outcome, _judgedAt[judgedBy]), (row.Outcome, row.JudgedAt));
        Assert.Equal((_judgedAt[firedBy], PolicyId, policy), (row.LastFiredAt, row.LastFiredPolicyId, row.LastFiredPolicyName));
        Assert.Null(row.NotJudgedReason);
    }

    [Then("the caller reads {int} last judgment(s) of {string}")]
    public void TheCallerReads(int count, string evaluation)
    {
        var read = Assert.IsAssignableFrom<IGenericResult<IReadOnlyList<EvaluationLastJudgment>>>(_read);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        Assert.Equal(count, Assert.IsAssignableFrom<IReadOnlyList<EvaluationLastJudgment>>(read.Value).Count(judgment => judgment.EvaluationId == _evaluations[evaluation]));
    }
}
