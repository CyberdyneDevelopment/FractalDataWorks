using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.ExecutionMonitor;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// What one scenario of ExecutionMonitorRunSweep.feature (FDW-9502) holds: one pipeline an ExecutionMonitor evaluation watches, its runs behind the executions contract,
/// and the real evaluation path (attached evaluations, the real evaluator, the entries) that every copy's sweep judges through. The entries are one store, as the two
/// copies of an A/B slot app share ops.EvaluationEntry.
/// </summary>
internal sealed class ExecutionMonitorRunSweepScenario
{
    private const string DataStore = "ConfigurationDb";

    private readonly Guid _pipelineId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Mock<IPolicies> _policies = new();
    private readonly Mock<IExecutionMonitorSubjects> _subjects = new();
    private readonly List<IExecutionItem> _running = [];
    private readonly Entries _entries = new();
    private ExecutionMonitorEvaluationConfiguration? _evaluation;
    private int _measured;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorRunSweepScenario"/> class.</summary>
    public ExecutionMonitorRunSweepScenario()
    {
        // The rule's policy is read before it acts (SubjectEvaluations.Fire reads its type to know when it acts): a policy that acts when it fires, whichever Id the rule gives.
        _policies.Setup(policies => policies.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => GenericResult<Policy>.Success(new Policy(id, "turn-it-off", PolicyTypes.ByName("DisablePipeline"), PolicyTypes.ByName("DisablePipeline").NewConfiguration())));
        _policies.Setup(policies => policies.Act(It.IsAny<Guid>(), It.IsAny<PolicyFiring<IEvaluationSubject>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        _subjects.Setup(subjects => subjects.Of(It.IsAny<IEvaluationSubjectKind>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<WatchedSubject>>.Success([new WatchedSubject(_pipelineId, _tenantId)]));
    }

    public int Measured => Volatile.Read(ref _measured);

    public int PolicyActed => _policies.Invocations.Count(invocation => string.Equals(invocation.Method.Name, nameof(IPolicies.Act), StringComparison.Ordinal));

    public int SubjectsRead => _subjects.Invocations.Count;

    // The entries both copies share: an entry stays open until it is left, so a second Enter of the same key answers false.
    private sealed class Entries : IEvaluationEntries
    {
        private readonly HashSet<EvaluationEntryKey> _open = [];

        public Task<IGenericResult<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            lock (_open)
            {
                return Task.FromResult(GenericResult<bool>.Success(_open.Add(key)));
            }
        }

        public Task<IGenericResult> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            lock (_open)
            {
                _open.Remove(key);
            }

            return Task.FromResult(GenericResult.Success());
        }
    }

    private sealed class Judgments : IEvaluationJudgments
    {
        public Task<IGenericResult> Keep(EvaluationJudgment judgment, CancellationToken cancellationToken = default) => Task.FromResult(GenericResult.Success());
    }

    // The real evaluator, counting each measure.
    private sealed class Measuring(ExecutionMonitorEvaluator evaluator, ExecutionMonitorRunSweepScenario scenario) : IEvaluator<PipelineWatch>
    {
        public string Id => evaluator.Id;

        public string ServiceType => evaluator.ServiceType;

        public bool IsAvailable => evaluator.IsAvailable;

        public async Task<IGenericResult<Measurement>> Measure(PipelineWatch subject, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref scenario._measured);
            return await evaluator.Measure(subject, cancellationToken);
        }

        public Task<IGenericResult<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default) => evaluator.Execute<T>(command, cancellationToken);

        public Task<IGenericResult> Execute(IGenericCommand command, CancellationToken cancellationToken = default) => evaluator.Execute(command, cancellationToken);
    }

    public void Watched(int runWithinSeconds) => _evaluation = new ExecutionMonitorEvaluationConfiguration
    {
        Id = Guid.NewGuid(), Name = "Nightly load in time", Domain = "Evaluation", Implementation = "ExecutionMonitor", IsEnabled = true, FiresOnEntry = true,
        ExpectationSource = "Stated", RunWithinSeconds = runWithinSeconds,
        Rules =
        [
            new EvaluationRuleConfiguration
            {
                Id = Guid.NewGuid(), Ordinal = 1, PolicyId = Guid.NewGuid(),
                FilterGroups =
                [
                    new EvaluationFilterGroupConfiguration
                    {
                        Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                        Conditions =
                        [
                            new EvaluationFilterConditionConfiguration
                            {
                                Id = Guid.NewGuid(), FieldName = ExecutionMonitorEvaluator.Overrun, Operator = "Equal", Value = "true", DataType = "Boolean", Ordinal = 1,
                            },
                        ],
                    },
                ],
            },
        ],
    };

    public void RunStarted(int secondsAgo)
    {
        var started = DateTimeOffset.UtcNow.AddSeconds(-secondsAgo);
        var run = new Mock<IExecutionItem>();
        var id = Guid.NewGuid();
        run.Setup(item => item.Id).Returns(id);
        run.Setup(item => item.CreatedAt).Returns(started.AddSeconds(-1));
        run.Setup(item => item.StartedAt).Returns(started);
        _running.Add(run.Object);
    }

    /// <summary>
    /// A copy with the role stated runs one pass of its sweep. Its role answers that once and standby after it, so the sweep is stopped once it has asked a second
    /// time: by then the first pass, judgment and policy included, has ended, and no second pass judges.
    /// </summary>
    public async Task OneSweep(bool live)
    {
        var role = new StandbyCopyScenario.ScriptedRole(live ? StandbyCopyScenario.Live() : StandbyCopyScenario.Standby(), StandbyCopyScenario.Standby());
        var sweep = new ExecutionMonitorRunSweep(role, new ExecutionMonitorSettings(1), Services().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await sweep.StartAsync(cancellation.Token);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && role.Asked < 2)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await sweep.StopAsync(CancellationToken.None);
    }

    // What the sweep reads, as the ETL host registers it: the watched subjects, the pipeline, the executions and the evaluations of a PipelineWatch.
    private ServiceProvider Services()
    {
        var pipeline = new Mock<IPipelineImplementationConfiguration>();
        pipeline.Setup(found => found.Name).Returns("Nightly load");
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines.Setup(provider => provider.Get(_pipelineId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(pipeline.Object));
        var executions = new Mock<IExecutionTracker>();
        executions.Setup(tracker => tracker.Running(It.IsAny<IExecutionItemType>(), _pipelineId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<IExecutionItem>>.Success([.. _running]));
        executions.Setup(tracker => tracker.Last(It.IsAny<IExecutionItemType>(), _pipelineId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<ExecutionItemFound>.Success(new ExecutionItemFound([.. _running.Take(1)])));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(context => context.Current);
        return new ServiceCollection()
            .AddSingleton(_subjects.Object)
            .AddSingleton(pipelines.Object)
            .AddSingleton(executions.Object)
            .AddSingleton(accessor.Object)
            .AddSingleton<IEvaluations<PipelineWatch>>(Evaluations(executions.Object))
            .BuildServiceProvider();
    }

    private SubjectEvaluations<PipelineWatch> Evaluations(IExecutionTracker executions)
    {
        var evaluation = Assert.IsType<ExecutionMonitorEvaluationConfiguration>(_evaluation);
        var link = new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = _pipelineId, EvaluationId = evaluation.Id, TenantId = _tenantId };
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(Links(command, target, link)));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(DataStore)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var stored = new Mock<IEvaluationConfigurationProvider>();
        stored.Setup(p => p.Get(evaluation.Id, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEvaluationImplementationConfiguration>.Success(evaluation));
        var factory = new ExecutionMonitorEvaluatorFactory(executions, stored.Object, NullLogger<ExecutionMonitorEvaluatorFactory>.Instance);
        var evaluators = new Mock<IEvaluationServiceProvider>();
        evaluators.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns((IGenericConfiguration configuration, CancellationToken _) => Task.FromResult(Built(factory.Create((ExecutionMonitorEvaluationConfiguration)configuration))));
        return new SubjectEvaluations<PipelineWatch>(new AttachedEvaluations(gateways.Object, stored.Object, DataStore), evaluators.Object, _policies.Object, _entries, new Judgments());
    }

    private IGenericResult<IEvaluatorService> Built(IGenericResult<ExecutionMonitorEvaluator> created) =>
        created.IsSuccess && created.Value is { } evaluator
            ? GenericResult<IEvaluatorService>.Success(new Measuring(evaluator, this))
            : created.ToNewResult<IEvaluatorService>();

    // Answers a query of the pipeline's link table with the one link, filtered by the query's own criteria (SubjectId, IsCurrent, IsDeleted).
    private static IGenericResult<IEnumerable<EvaluationLinkConfiguration>> Links(IDataCommand command, DataStoreTarget target, EvaluationLinkConfiguration link)
    {
        Assert.Equal(EvaluationSubjectKinds.ByName("Pipeline").ContainerName, target.Container);
        var filter = Assert.IsType<QueryCommand<EvaluationLinkConfiguration>>(command).Filter?.Root;
        Assert.NotNull(filter);
        return GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(
        [
            .. new[] { link }.Where(candidate => InMemoryQuery.Matches(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["SubjectId"] = candidate.SubjectId, ["IsCurrent"] = candidate.IsCurrent, ["IsDeleted"] = candidate.IsDeleted,
                },
                filter,
                NullLogger.Instance).Value),
        ]);
    }
}
