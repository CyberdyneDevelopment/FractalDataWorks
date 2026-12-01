using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// Tests for the executor that reports a flow's components to the evaluation evaluator (FDW-3865): the progress the executor runs the flow with reports every component that
/// finishes, the caller's own progress is told too, and the executor does not answer before the reports are made.
/// </summary>
public sealed class RunEvaluationFlowExecutorTests
{
    private sealed class Component(string name) : IFlowComponent
    {
        public string Name { get; } = name;

        public IReadOnlyList<string> Inputs { get; } = [];

        public IReadOnlyList<string> Outputs { get; } = [];

        public Task<IGenericResult> Run(IFlowPorts ports, CancellationToken cancellationToken = default) => Task.FromResult<IGenericResult>(GenericResult.Success());
    }

    private sealed class FinishesComponents(params IFlowComponent[] components) : IFlowExecutor
    {
        public Task<IGenericResult<FlowRunReport>> Run(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FlowRunOutcome> Execute(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
        {
            foreach (var component in components)
            {
                (options.Progress as IFlowRunTimedProgress)!.ComponentFinished(component, [], TimeSpan.FromMilliseconds(5));
            }

            return Task.FromResult(new FlowRunOutcome(GenericResult.Success(), null));
        }
    }

    private sealed class SlowEvaluator : IEvaluator
    {
        public List<string> Reported { get; } = [];

        public async Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default)
        {
            await Task.Delay(30, cancellationToken);
            lock (Reported)
            {
                Reported.Add(subject.Name);
            }

            return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], []));
        }

        public Task<IGenericResult<EvaluationReport>> Judge(
            EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Run evaluation reporting never judges a held set of evaluations.");

        public IReadOnlyList<EvaluationMatch> Holds(
            EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, string escalation) =>
            throw new NotSupportedException("Run evaluation reporting never asks which rules hold a consequence.");
    }

    private sealed class Told : IFlowRunProgress
    {
        public List<string> Components { get; } = [];

        public void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links) => Components.Add(component.Name);
    }

    private static readonly IReadOnlyDictionary<string, Guid> Ids = new Dictionary<string, Guid>
    {
        ["a"] = Guid.Parse("55555555-5555-4555-8555-555555555551"),
        ["b"] = Guid.Parse("55555555-5555-4555-8555-555555555552"),
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task EveryComponentThatFinishesIsReportedBeforeTheExecutorAnswers()
    {
        var evaluator = new SlowEvaluator();
        var executor = new RunEvaluationFlowExecutor(
            new FinishesComponents(new Component("a"), new Component("b")), "load", Guid.NewGuid(), Guid.NewGuid(), Ids, evaluator, TimeSpan.FromSeconds(30), NullLogger.Instance);

        var outcome = await executor.Execute(new FlowGraph([], [], []), new FlowRunOptions { LinkCapacity = 2 }, TestContext.Current.CancellationToken);

        outcome.Result.IsSuccess.ShouldBeTrue();
        evaluator.Reported.ShouldBe(["load/a", "load/b"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheCallersOwnProgressIsToldToo()
    {
        var told = new Told();
        var executor = new RunEvaluationFlowExecutor(
            new FinishesComponents(new Component("a")), "load", Guid.NewGuid(), null, Ids, new SlowEvaluator(), TimeSpan.FromSeconds(30), NullLogger.Instance);

        await executor.Execute(new FlowGraph([], [], []), new FlowRunOptions { LinkCapacity = 2, Progress = told }, TestContext.Current.CancellationToken);

        told.Components.ShouldBe(["a"]);
    }
}
