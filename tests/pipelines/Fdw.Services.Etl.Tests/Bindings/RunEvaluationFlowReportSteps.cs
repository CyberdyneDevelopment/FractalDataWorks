using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunEvaluationFlowReports.feature (FDW-3865, FDW-9493, FDW-9496): <see cref="RunEvaluationFlowExecutor"/> over a flow whose components finish, and evaluations of a
/// component's run that take their time.
/// </summary>
[Binding]
internal sealed class RunEvaluationFlowReportSteps
{
    private static readonly IReadOnlyDictionary<string, Guid> Ids = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        ["a"] = Guid.Parse("55555555-5555-4555-8555-555555555551"),
        ["b"] = Guid.Parse("55555555-5555-4555-8555-555555555552"),
    };

    private readonly SlowEvaluator _evaluator = new();
    private readonly List<IFlowComponent> _components = [];
    private string _pipeline = string.Empty;
    private Told? _told;
    private FlowRunOutcome? _outcome;

    private sealed class Component(string name) : IFlowComponent
    {
        public string Name { get; } = name;

        public IReadOnlyList<string> Inputs { get; } = [];

        public IReadOnlyList<string> Outputs { get; } = [];

        public Task<IGenericResult> Run(IFlowPorts ports, CancellationToken cancellationToken = default) => Task.FromResult<IGenericResult>(GenericResult.Success());
    }

    private sealed class FinishesComponents(IReadOnlyList<IFlowComponent> components) : IFlowExecutor
    {
        public Task<IGenericResult<FlowRunReport>> Run(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FlowRunOutcome> Execute(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
        {
            foreach (var component in components)
            {
                Assert.IsAssignableFrom<IFlowRunTimedProgress>(options.Progress).ComponentFinished(component, [], TimeSpan.FromMilliseconds(5));
            }

            return Task.FromResult(new FlowRunOutcome(GenericResult.Success(), null));
        }
    }

    private sealed class SlowEvaluator : IEvaluations<ComponentRun>
    {
        public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
            IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

        public List<string> Reported { get; } = [];

        public async Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, CancellationToken cancellationToken = default)
        {
            await Task.Delay(30, cancellationToken);
            lock (Reported)
            {
                Reported.Add(subject.Name);
            }

            return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], []));
        }

        public Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, IReadOnlyList<Evaluation<ComponentRun>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Run evaluation reporting never judges a held set of evaluations.");

        public Task<IGenericResult<IReadOnlyList<Evaluation<ComponentRun>>>> Attached(
            ComponentRun subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Run evaluation reporting never reads the evaluations attached elsewhere.");

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(ComponentRun subject, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Run evaluation reporting never asks which rules hold.");

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(
            ComponentRun subject, IReadOnlyList<Evaluation<ComponentRun>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Run evaluation reporting never asks which rules hold.");
    }

    private sealed class Told : IFlowRunProgress
    {
        public List<string> Components { get; } = [];

        public void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links) => Components.Add(component.Name);
    }

    [Given("a flow of the pipeline {string} whose components {string} and {string} finish")]
    public void AFlowWhoseComponentsFinish(string pipeline, string first, string second)
    {
        _pipeline = pipeline;
        _components.AddRange([new Component(first), new Component(second)]);
    }

    [Given("a flow of the pipeline {string} whose component {string} finishes")]
    public void AFlowWhoseComponentFinishes(string pipeline, string component)
    {
        _pipeline = pipeline;
        _components.Add(new Component(component));
    }

    // Why a step: the scenario says what it relies on; the evaluator is the one these steps build, which waits 30 ms over each report.
    [Given("an evaluator that takes its time over each report")]
    public static void ASlowEvaluator()
    {
    }

    [Given("the caller watches the flow's progress")]
    public void TheCallerWatches() => _told = new Told();

    [When("the reporting executor runs the flow")]
    public async Task TheExecutorRuns() =>
        _outcome = await new RunEvaluationFlowExecutor(
                new FinishesComponents(_components), _pipeline, Guid.NewGuid(), Guid.NewGuid(), Ids, _evaluator, TimeSpan.FromSeconds(30), TimeProvider.System, NullLogger.Instance)
            .Execute(new FlowGraph([], [], []), new FlowRunOptions { LinkCapacity = 2, Progress = _told }, TestContext.Current.CancellationToken);

    [Then("the flow succeeds")]
    public void TheFlowSucceeds() => Assert.True(Assert.IsType<FlowRunOutcome>(_outcome).Result.IsSuccess);

    [Then("the components {string} and {string} were reported, in that order")]
    public void TheComponentsWereReported(string first, string second) => Assert.Equal(new[] { first, second }, _evaluator.Reported);

    [Then("the caller was told the component {string} finished")]
    public void TheCallerWasTold(string component) => Assert.Equal(new[] { component }, Assert.IsType<Told>(_told).Components);
}
