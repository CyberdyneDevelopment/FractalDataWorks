using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.DataTests.Logging;
using Fdw.Testing.DataTests;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataTests.Runs;

/// <summary>Runs saved suites, in the caller's own call or after it, and records each as a <c>Test</c> run.</summary>
public sealed class DataTestRuns : IDataTestRuns
{
    private const string NotRun = "NotRun";
    private const string OrdinalParameter = "Ordinal";
    private const string TextParameter = "Text";

    // Whole numbers, so a store that reads a date-like string as a date cannot change them.
    private const string StartedAtParameter = "StartedAtUtcTicks";
    private const string DurationParameter = "DurationTicks";

    private readonly IDataTestSuiteConfigurationProvider _suites;
    private readonly IExecutionTracker _tracker;
    private readonly DataTestRunControl _control;
    private readonly DataTestRunHost _host;
    private readonly DataTestRunContext _context;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<DataTestRuns> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataTestRuns"/> class.</summary>
    /// <param name="suites">The saved suites.</param>
    /// <param name="tracker">The run record.</param>
    /// <param name="control">The runs this process is running.</param>
    /// <param name="host">Runs the submitted runs.</param>
    /// <param name="context">What the steps work with.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="logger">The logger.</param>
    public DataTestRuns(
        IDataTestSuiteConfigurationProvider suites,
        IExecutionTracker tracker,
        DataTestRunControl control,
        DataTestRunHost host,
        DataTestRunContext context,
        IAuthenticationContextAccessor authentication,
        ILogger<DataTestRuns>? logger = null)
    {
        _suites = suites;
        _tracker = tracker;
        _control = control;
        _host = host;
        _context = context;
        _authentication = authentication;
        _logger = logger ?? NullLogger<DataTestRuns>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataTestRun>> Run(string suiteName, string triggerSource, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suiteName);
        ArgumentException.ThrowIfNullOrWhiteSpace(triggerSource);

        var ready = await Ready(suiteName, cancellationToken).ConfigureAwait(false);
        if (!ready.HasSucceeded(out var readyValue) || readyValue is not { } planned)
            return ready.PassUp<DataTestRun>();

        var opened = await Open(planned.Tenant, suiteName, triggerSource, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is not { } started)
            return opened.PassUp<DataTestRun>();

        using var held = _control.Hold(started.Item.Id, cancellationToken);
        return await Finish(started, suiteName, triggerSource, planned.Document, held).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Submit(string suiteName, string triggerSource, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suiteName);
        ArgumentException.ThrowIfNullOrWhiteSpace(triggerSource);

        var ready = await Ready(suiteName, cancellationToken).ConfigureAwait(false);
        if (!ready.HasSucceeded(out var readyValue) || readyValue is not { } planned)
            return ready.PassUp<Guid>();

        // The place is taken before the run is recorded, so a refused submit records nothing.
        var place = _host.Take(suiteName);
        if (!place.HasSucceeded(out var placeValue) || placeValue is not { } taken)
            return place.PassUp<Guid>();

        var handedOn = false;
        try
        {
            var opened = await Open(planned.Tenant, suiteName, triggerSource, cancellationToken).ConfigureAwait(false);
            if (!opened.HasSucceeded(out var openedValue) || openedValue is not { } started)
                return opened.PassUp<Guid>();

            // Held before the id is answered, so the caller can cancel the run as soon as they know it.
            var held = _control.Hold(started.Item.Id, _host.Stopping);
            _host.Start(
                started.Item.Id, taken, held,
                services => services.GetRequiredService<DataTestRuns>().Finish(started, suiteName, triggerSource, planned.Document, held));
            handedOn = true;
            return Result<Guid>.Succeeded(started.Item.Id);
        }
        finally
        {
            if (!handedOn)
                taken.Dispose();
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataTestRunReport>> Read(Guid executionId, CancellationToken cancellationToken = default)
    {
        var found = await _tracker.GetItem(executionId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<DataTestRunReport>();
        if (foundValue is not { } run || run.ItemType.Id != ExecutionItemTypes.Test.Id)
            return Failure.From(DataTestRunsLog<DataTestRuns>.RunNotFound(_logger, executionId));

        var recorded = await _tracker.GetItems(Correlation(executionId), cancellationToken).ConfigureAwait(false);
        if (!recorded.HasSucceeded(out var recordedValue) || recordedValue is not { } items)
            return recorded.PassUp<DataTestRunReport>();

        var scenarios = new List<DataTestScenarioReport>();
        foreach (var scenario in items.Where(item => item.ParentId == executionId))
        {
            if (Ordinal(scenario) is not { } place)
                return Failure.From(DataTestRunsLog<DataTestRuns>.RecordIncomplete(_logger, executionId, scenario.Id));

            var steps = new List<DataTestStepReport>();
            foreach (var step in items.Where(item => item.ParentId == scenario.Id))
            {
                if (StepReport(step) is not { } read)
                    return Failure.From(DataTestRunsLog<DataTestRuns>.RecordIncomplete(_logger, executionId, step.Id));

                steps.Add(read);
            }

            scenarios.Add(new DataTestScenarioReport(
                place, scenario.Name, scenario.State, scenario.ResultCode, scenario.ResultMessage, scenario.StartedAt, scenario.CompletedAt,
                [.. steps.OrderBy(step => step.Ordinal)]));
        }

        return Result<DataTestRunReport>.Succeeded(new DataTestRunReport(
            run.Id, run.Name, run.State, run.StartedAt, run.CompletedAt, run.ResultMessage, [.. scenarios.OrderBy(scenario => scenario.Ordinal)]));
    }

    private static string Correlation(Guid runId) => runId.ToString("D", CultureInfo.InvariantCulture);

    private static string? Parameter(IExecutionItem item, string name)
        => item.Parameters.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

    private static int? Ordinal(IExecutionItem item)
        => int.TryParse(Parameter(item, OrdinalParameter), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ordinal) ? ordinal : null;

    // The times are the runner's: the item's own dates are when the record was written, after the whole scenario ran.
    private static Dictionary<string, object?> StepParameters(int ordinal, DataTestStepResult step)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [OrdinalParameter] = ordinal.ToString(CultureInfo.InvariantCulture),
            [TextParameter] = step.Step.PickleStep.Text,
            [StartedAtParameter] = step.StartedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            [DurationParameter] = step.Duration.Ticks.ToString(CultureInfo.InvariantCulture),
        };
    }

    // Null for a broken record: no place or text, one time without the other, or a time that is no whole number. A run recorded before
    // the times were kept holds neither.
    private static DataTestStepReport? StepReport(IExecutionItem step)
    {
        if (Ordinal(step) is not { } position || Parameter(step, TextParameter) is not { } text)
            return null;

        if (Parameter(step, StartedAtParameter) is null && Parameter(step, DurationParameter) is null)
            return new DataTestStepReport(position, text, step.ResultCode, step.ResultMessage, StartedAt: null, Duration: null);

        return Ticks(step, StartedAtParameter) is { } began && Ticks(step, DurationParameter) is { } took
            ? new DataTestStepReport(
                position, text, step.ResultCode, step.ResultMessage, new DateTimeOffset(began, TimeSpan.Zero), TimeSpan.FromTicks(took))
            : null;
    }

    private static long? Ticks(IExecutionItem item, string name)
        => long.TryParse(Parameter(item, name), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ? ticks : null;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PlannedRun>> Ready(string suiteName, CancellationToken cancellationToken)
    {
        if (_authentication.Current?.ActiveTenantId is not { } tenant || tenant == Guid.Empty)
            return Failure.From(DataTestRunsLog<DataTestRuns>.CallerHasNoTenant(_logger, suiteName));

        var found = await _suites.Get(suiteName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<PlannedRun>();
        if (foundValue is not { } suite)
            return Failure.From(DataTestRunsLog<DataTestRuns>.SuiteNotFound(_logger, suiteName));

        var read = DataTestSuiteText.Read(suite, _logger);
        return !read.HasSucceeded(out var readValue) || readValue is not { } document
            ? read.PassUp<PlannedRun>()
            : Result<PlannedRun>.Succeeded(new PlannedRun(tenant, document));
    }

    // The run starts as running: it runs now, and was never scheduled.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<HeldExecutionItem>> Open(Guid tenant, string suiteName, string triggerSource, CancellationToken cancellationToken)
    {
        var runId = Guid.CreateVersion7();
        return _tracker.CreateItem(
            new ExecutionItemStart(runId, ExecutionItemTypes.Test, suiteName, ExecutionStateTypes.Running)
            {
                TenantId = tenant,
                TriggerSource = triggerSource,
                CorrelationId = Correlation(runId),
            },
            parent: null,
            cancellationToken);
    }

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataTestRun>> Finish(
        HeldExecutionItem started, string suiteName, string triggerSource, DataTestDocument document, DataTestRunHandle held)
    {
        var run = started.Item;
        var results = new List<DataTestScenarioResult>(document.Pickles.Count);

        // The record is written with no token from here on: a cancelled run has to say that it was cancelled, and what it did not run.
        var recorded = await RunScenarios(started, triggerSource, suiteName, document.Pickles, held, results).ConfigureAwait(false);
        if (!recorded.IsSuccess)
        {
            var closed = await End(run.Id, ExecutionStateTypes.Failed, ExecutionStateTypes.Failed.Name, recorded.CurrentMessage).ConfigureAwait(false);
            if (recorded.IsCancelled)
                return recorded.PassUp<DataTestRun>();
            if (closed.IsCancelled)
                return closed.PassUp<DataTestRun>();

            return closed.IsSuccess
                ? recorded.PassUp<DataTestRun>()
                : Failure.Combine([recorded, closed]);
        }

        var scenarios = document.Pickles.Count;
        var notPassed = results.Count(result => result.Outcome.Id != ScenarioOutcomes.Passed.Id);
        IExecutionStateType state;
        Result ended;
        if (held.Token.IsCancellationRequested)
        {
            state = ExecutionStateTypes.Cancelled;
            ended = await End(run.Id, state, state.Name, DataTestRunsLog<DataTestRuns>.RunCancelled(_logger, run.Id, results.Count, scenarios).Message)
                .ConfigureAwait(false);
        }
        else if (notPassed > 0)
        {
            state = ExecutionStateTypes.Failed;
            ended = await End(run.Id, state, state.Name, DataTestRunsLog<DataTestRuns>.RunNotPassed(_logger, run.Id, notPassed, scenarios).Message)
                .ConfigureAwait(false);
        }
        else
        {
            state = ExecutionStateTypes.Completed;
            ended = await _tracker.Close(run.Id, state, cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }

        if (!ended.IsSuccess)
            return ended.PassUp<DataTestRun>();

        DataTestRunsLog<DataTestRuns>.RunEnded(_logger, run.Id, suiteName, state.Name);
        return Result<DataTestRun>.Succeeded(new DataTestRun(run.Id, state, results));
    }

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RunScenarios(
        HeldExecutionItem run, string triggerSource, string suiteName, IReadOnlyList<DataTestPickle> pickles,
        DataTestRunHandle held, List<DataTestScenarioResult> results)
    {
        var runId = run.Item.Id;
        DataTestRunsLog<DataTestRuns>.RunStarted(_logger, runId, suiteName, pickles.Count);

        // Every scenario is in the record before the first runs, so a run that stops part way shows which did not.
        var items = new List<HeldExecutionItem>(pickles.Count);
        for (var ordinal = 0; ordinal < pickles.Count; ordinal++)
        {
            var created = await _tracker.CreateItem(
                new ExecutionItemStart(Guid.CreateVersion7(), ExecutionItemTypes.Step, pickles[ordinal].Name, ExecutionStateTypes.Initialized)
                {
                    TriggerSource = triggerSource,
                    CorrelationId = Correlation(runId),
                    Parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { [OrdinalParameter] = ordinal.ToString(CultureInfo.InvariantCulture) },
                },
                run,
                CancellationToken.None).ConfigureAwait(false);
            if (!created.IsSuccess && !created.IsNone)
                return created.WithoutValue();

            // A None is no record to run the scenario under, so the run cannot go on: it is a failure, not a success.
            if (!created.HasSucceeded(out var createdValue) || createdValue is not { } item)
                return Failure.From(DataTestRunsLog<DataTestRuns>.ItemNotCreated(_logger, runId, pickles[ordinal].Name));

            items.Add(item);
        }

        for (var ordinal = 0; ordinal < pickles.Count; ordinal++)
        {
            var recorded = held.Token.IsCancellationRequested
                ? await End(items[ordinal].Item.Id, ExecutionStateTypes.Cancelled, NotRun, DataTestRunsLog<DataTestRuns>.ScenarioNotRun(_logger, pickles[ordinal].Name).Message)
                    .ConfigureAwait(false)
                : await RunScenario(runId, items[ordinal], triggerSource, pickles[ordinal], results, held.Token).ConfigureAwait(false);
            if (!recorded.IsSuccess)
                return recorded;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RunScenario(
        Guid runId, HeldExecutionItem scenario, string triggerSource, DataTestPickle pickle, List<DataTestScenarioResult> results,
        CancellationToken runToken)
    {
        var itemId = scenario.Item.Id;
        var started = await _tracker.TransitionState(itemId, ExecutionStateTypes.Running, cancellationToken: CancellationToken.None)
            .ConfigureAwait(false);
        if (!started.IsSuccess)
            return started;

        var executed = await Execute(runId, pickle, runToken).ConfigureAwait(false);
        if (executed.HasSucceeded(out var executedValue) && executedValue is { } passing && passing.Outcome.Id == ScenarioOutcomes.Passed.Id)
        {
            var kept = await RecordSteps(scenario, runId, triggerSource, passing).ConfigureAwait(false);
            if (!kept.IsSuccess)
                return kept;

            results.Add(passing);
            return await End(itemId, ExecutionStateTypes.Completed, passing.Outcome.Name, resultMessage: null).ConfigureAwait(false);
        }

        // A step that gives up because the run was cancelled says so as a failure, which is not the test's outcome.
        if (runToken.IsCancellationRequested)
            return await Cancelled(itemId, pickle).ConfigureAwait(false);

        if (executedValue is not { } result)
        {
            var closed = await End(itemId, ExecutionStateTypes.Failed, ScenarioOutcomes.Failed.Name, executed.CurrentMessage).ConfigureAwait(false);
            return !closed.IsSuccess ? closed : executed.PassUp();
        }

        var steps = await RecordSteps(scenario, runId, triggerSource, result).ConfigureAwait(false);
        if (!steps.IsSuccess)
            return steps;

        results.Add(result);
        var message = result.Steps.FirstOrDefault(step => step.Outcome.Id != ScenarioOutcomes.Passed.Id) is { } stopped
            ? DataTestRunsLog<DataTestRuns>.ScenarioStopped(
                _logger, pickle.Name, result.Outcome.Name, stopped.Step.PickleStep.Text, stopped.Reason ?? string.Empty).Message
            : DataTestRunsLog<DataTestRuns>.ScenarioStopped(_logger, pickle.Name, result.Outcome.Name, string.Empty, string.Empty).Message;

        // The event is on the scenario and on the run, so the run's log says which scenario and which step.
        foreach (var item in new[] { itemId, runId })
        {
            var logged = await _tracker.RecordEvent(item, result.Outcome.Name, message, cancellationToken: CancellationToken.None)
                .ConfigureAwait(false);
            // A None is an event written with nothing to hand back, so only a failure or a cancel stops here.
            if (!logged.IsSuccess && !logged.IsNone)
                return logged.WithoutValue();
        }

        return await End(itemId, ExecutionStateTypes.Failed, result.Outcome.Name, message).ConfigureAwait(false);
    }

    [RunsToCompletion("The record is of work already done; a stop would leave it missing.")]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RecordSteps(HeldExecutionItem scenario, Guid runId, string triggerSource, DataTestScenarioResult result)
    {
        for (var ordinal = 0; ordinal < result.Steps.Count; ordinal++)
        {
            var step = result.Steps[ordinal];

            // The text is a parameter and not the item's name: a name is short, and a step's text is not.
            var created = await _tracker.CreateItem(
                new ExecutionItemStart(
                    Guid.CreateVersion7(), ExecutionItemTypes.Task, string.Create(CultureInfo.InvariantCulture, $"Step {ordinal + 1}"),
                    ExecutionStateTypes.Running)
                {
                    TriggerSource = triggerSource,
                    CorrelationId = Correlation(runId),
                    Parameters = StepParameters(ordinal, step),
                },
                scenario,
                CancellationToken.None).ConfigureAwait(false);
            if (!created.IsSuccess && !created.IsNone)
                return created.WithoutValue();

            if (!created.HasSucceeded(out var createdValue) || createdValue is not { } item)
                return Failure.From(DataTestRunsLog<DataTestRuns>.ItemNotCreated(_logger, runId, step.Step.PickleStep.Text));

            IExecutionStateType state = step.Outcome.Id == ScenarioOutcomes.Passed.Id ? ExecutionStateTypes.Completed
                : step.Outcome.Id == ScenarioOutcomes.Skipped.Id ? ExecutionStateTypes.Skipped
                : ExecutionStateTypes.Failed;
            var closed = await End(item.Item.Id, state, step.Outcome.Name, step.Reason).ConfigureAwait(false);
            if (!closed.IsSuccess)
                return closed;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(22207, 22208)]
    private async Task<Result<DataTestScenarioResult>> Execute(Guid runId, DataTestPickle pickle, CancellationToken runToken)
    {
        try
        {
            return Result<DataTestScenarioResult>.Succeeded(
                await DataTestScenarioRunner.Run(pickle, _context, runToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (runToken.IsCancellationRequested)
        {
            return Failure.From(DataTestRunsLog<DataTestRuns>.ScenarioCancelled(_logger, pickle.Name));
        }
        catch (Exception exception)
        {
            return Failure.From(DataTestRunsLog<DataTestRuns>.ScenarioThrew(_logger, exception, runId, pickle.Name));
        }
    }

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Cancelled(Guid itemId, DataTestPickle pickle)
        => End(itemId, ExecutionStateTypes.Cancelled, ExecutionStateTypes.Cancelled.Name, DataTestRunsLog<DataTestRuns>.ScenarioCancelled(_logger, pickle.Name).Message);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private Task<Result> End(Guid itemId, IExecutionStateType state, string resultCode, string? resultMessage)
        => _tracker.Close(itemId, state, resultCode, resultMessage, CancellationToken.None);

    private sealed record PlannedRun(Guid Tenant, DataTestDocument Document);
}
