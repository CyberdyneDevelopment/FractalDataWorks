using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunEvaluationProgress.feature (FDW-3865, FDW-9493, FDW-9496): <see cref="RunEvaluationProgress"/> of the run "load" over the link counts the feature
/// describes, and evaluations of a component's run that answer, throw or never answer as the scenario states.
/// </summary>
[Binding]
internal sealed class RunEvaluationProgressSteps : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Run = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid CleanId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyDictionary<string, Guid> Ids = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase)
    {
        ["extract"] = Guid.Parse("44444444-4444-4444-8444-444444444441"),
        ["clean"] = CleanId,
        ["write"] = Guid.Parse("44444444-4444-4444-8444-444444444443"),
    };

    // The components of the run "load", by name.
    private static readonly Dictionary<string, Component> Components = new(StringComparer.Ordinal)
    {
        ["extract"] = new("extract", [], ["output"]),
        ["clean"] = new("clean", ["input"], ["output", "rejects"], "rejects"),
        ["write"] = new("write", ["input"], []),
        ["unknown"] = new("unknown", ["input"], []),
    };

    private readonly Evaluator _evaluator = new();
    private IEvaluations<ComponentRun>? _answering;
    private HungEvaluator? _hung;
    private Told? _told;
    private Guid? _run = Run;
    private TimeSpan _limit = TimeSpan.FromSeconds(30);
    private RunEvaluationProgress? _progress;
    private Exception? _refused;

    private sealed class Component(string name, IReadOnlyList<string> inputs, IReadOnlyList<string> outputs, params string[] errors) : IFlowComponent, IFlowErrorOutputs
    {
        public string Name { get; } = name;

        public IReadOnlyList<string> Inputs { get; } = inputs;

        public IReadOnlyList<string> Outputs { get; } = outputs;

        public IReadOnlyList<string> ErrorOutputs { get; } = errors;

        public Task<IGenericResult> Run(IFlowPorts ports, CancellationToken cancellationToken = default) => Task.FromResult<IGenericResult>(GenericResult.Success());
    }

    private sealed class Evaluator : IEvaluations<ComponentRun>
    {
        public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
            IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

        private int _calls;

        public bool ThrowsFirst { get; set; }

        public List<ComponentRun> Reports { get; } = [];

        public Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, CancellationToken cancellationToken = default)
        {
            lock (Reports)
            {
                Reports.Add(subject);
            }

            return ThrowsFirst && Interlocked.Increment(ref _calls) == 1
                ? throw new InvalidOperationException("source unreachable")
                : Task.FromResult(GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], [])));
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

    // An evaluator whose report never answers: it waits for ever, and stops only when the token it was given is cancelled (when it honours the token).
    private sealed class HungEvaluator(bool honoursTheToken) : IEvaluations<ComponentRun>
    {
        public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
            IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

        private readonly TaskCompletionSource _never = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _sawCancel = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Completes when the report was cancelled through its token: it is set by the evaluator's own continuation, which can run after Drain has returned.
        public Task SawCancel => _sawCancel.Task;

        public async Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, CancellationToken cancellationToken = default)
        {
            try
            {
                await (honoursTheToken ? _never.Task.WaitAsync(cancellationToken) : _never.Task).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _ = _sawCancel.TrySetResult();
                throw;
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

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static FlowLinkCount Link(string from, string output, string to, long rows) => new(new FlowLink(from, output, to, "input"), rows, 1, rows * 10);

    private static IReadOnlyList<FlowLinkCount> Links() =>
    [
        Link("extract", "output", "clean", 1000),
        Link("clean", "output", "write", 940),
        Link("clean", "rejects", "audit", 60),
    ];

    private RunEvaluationProgress Progress() =>
        _progress ??= new RunEvaluationProgress(
            "load", Tenant, _run, Ids, Assert.IsAssignableFrom<IEvaluations<ComponentRun>>(_answering), _told, _limit, new FixedTime(Now));

    private ComponentRun OneReport() => Assert.Single(_evaluator.Reports);

    // The run of a component as the progress states it, for the figures steps: its subject is the one the progress would give it.
    private static ComponentRun RunOf(string component, TimeSpan? runTime) =>
        RunEvaluationProgress.RunOf(Components[component], Links(), runTime, null, new ComponentRunSubject(CleanId, "load/" + component, Tenant, Run, Now));

    public void Dispose() => _progress?.Dispose();

    [Given("the evaluator answers every report")]
    public void TheEvaluatorAnswers() => _answering = _evaluator;

    [Given("the evaluator throws on its first report")]
    public void TheEvaluatorThrowsFirst()
    {
        _evaluator.ThrowsFirst = true;
        _answering = _evaluator;
    }

    [Given("the evaluator never answers, and ignores its token")]
    public void TheEvaluatorIgnoresItsToken() => _answering = _hung = new HungEvaluator(honoursTheToken: false);

    [Given("the evaluator never answers, and honours its token")]
    public void TheEvaluatorHonoursItsToken() => _answering = _hung = new HungEvaluator(honoursTheToken: true);

    [Given("a report limit of {int} milliseconds")]
    public void AReportLimit(int milliseconds) => _limit = TimeSpan.FromMilliseconds(milliseconds);

    [Given("the run has no Id")]
    public void TheRunHasNoId() => _run = null;

    [Given("the caller watches the run's progress")]
    public void TheCallerWatchesTheRun() => _told = new Told();

    [When("{string} finishes")]
    public void AComponentFinishes(string component) => Progress().ComponentFinished(Components[component], Links());

    [When("{string} finishes in {int} seconds")]
    public void AComponentFinishesIn(string component, int seconds) => Progress().ComponentFinished(Components[component], Links(), TimeSpan.FromSeconds(seconds));

    [When("the components {string} finish in turn")]
    public void TheComponentsFinish(string components)
    {
        foreach (var component in components.Split(", "))
        {
            AComponentFinishes(component);
        }
    }

    [When("the progress drains")]
    public Task TheProgressDrains() => Progress().Drain();

    [When("a progress with a report limit of {int} milliseconds is made")]
    public void AProgressIsMade(int milliseconds) =>
        _refused = Record.Exception(() => new RunEvaluationProgress("load", Tenant, Run, Ids, _evaluator, null, TimeSpan.FromMilliseconds(milliseconds), new FixedTime(Now)));

    // Why a timeout on the wait: a Drain that holds the run would never return, and the scenario would hang instead of failing.
    [Then("the progress drains within {int} seconds")]
    public Task TheProgressDrainsWithin(int seconds) => Progress().Drain().WaitAsync(TimeSpan.FromSeconds(seconds), TestContext.Current.CancellationToken);

    [Then("the report in flight saw its cancel within {int} seconds")]
    public Task TheReportSawItsCancel(int seconds) => Assert.IsType<HungEvaluator>(_hung).SawCancel.WaitAsync(TimeSpan.FromSeconds(seconds), TestContext.Current.CancellationToken);

    [Then("the figures of {string} are {int} rows in, {int} out and {int} rejected, with no run time")]
    public static void TheFiguresAre(string component, int rowsIn, int rowsOut, int rejected)
    {
        var figures = RunOf(component, null);
        Assert.Equal(((long)rowsIn, (long)rowsOut, (long)rejected), (figures.RowsIn, figures.RowsOut, figures.Rejected));
        Assert.Null(figures.RunTime);
    }

    [Then("the figures of {string} in {int} seconds carry the run time of {int} seconds")]
    public static void TheFiguresCarryTheRunTime(string component, int took, int runTime) =>
        Assert.Equal(TimeSpan.FromSeconds(runTime), RunOf(component, TimeSpan.FromSeconds(took)).RunTime);

    [Then("the one report is of the component {string} with its Id, for the tenant and the run, now")]
    public void TheOneReportIs(string name) => Assert.Equal((CleanId, name, Tenant, (Guid?)Run, Now), (OneReport().SubjectId, OneReport().Name, OneReport().TenantId, OneReport().RunId, OneReport().At));

    [Then("that report states {int} rejected and the run time of {int} seconds")]
    public void ThatReportStates(int rejected, int seconds)
    {
        Assert.Equal((long)rejected, OneReport().Rejected);
        Assert.Equal(TimeSpan.FromSeconds(seconds), OneReport().RunTime);
    }

    [Then("the components reported are {string}")]
    public void TheComponentsReported(string names) => Assert.Equal(names.Split(", "), _evaluator.Reports.Select(report => report.Name));

    [Then("no report carries a run Id")]
    public void NoReportCarriesARunId() => Assert.All(_evaluator.Reports, report => Assert.Null(report.RunId));

    [Then("the caller's progress was told of {string}")]
    public void TheCallersProgressWasTold(string component) => Assert.Equal(new[] { component }, Assert.IsType<Told>(_told).Components);

    [Then("{int} reports were made")]
    public void ReportsWereMade(int count) => Assert.Equal(count, _evaluator.Reports.Count);

    [Then("it is refused as out of range")]
    public void ItIsRefusedAsOutOfRange() => Assert.IsType<ArgumentOutOfRangeException>(_refused);
}
