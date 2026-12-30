using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// Measures a watched subject for ExecutionMonitor (FDW-9502) from the executions contract alone (<see cref="IExecutionTracker"/>): the subject's executions that run, the
/// newest one, and for a History expectation the newest that ended. It says whether one waited past the start limit, whether a run has run past the expected run time, and
/// whether a window or a due fire had no execution. It reads no table of the executor's own.
/// </summary>
/// <remarks>
/// The measurement is of one occurrence, which a rule that fires on entry fires once for: the overrunning run, else the late run or fire, else the due fire not seen, else
/// the window occurrence with no run.
/// </remarks>
public sealed class ExecutionMonitorEvaluator : EvaluatorBase<IEvaluationSubject, ExecutionMonitorEvaluationConfiguration>
{
    /// <summary>Whether a run or fire waited past StartWithinSeconds to start.</summary>
    public const string Late = "late";

    /// <summary>How long the run or fire that waited longest waited to start, or has waited.</summary>
    public const string StartDelay = "startDelay";

    /// <summary>Whether a running run has run past the expected run time.</summary>
    public const string Overrun = "overrun";

    /// <summary>How long the run that has run longest has run.</summary>
    public const string RunTime = "runTime";

    /// <summary>The run time expected.</summary>
    public const string ExpectedRunTime = "expectedRunTime";

    /// <summary>Whether a window or a due fire had no execution.</summary>
    public const string Missing = "missing";

    /// <summary>When the newest execution was queued.</summary>
    public const string LastRunAt = "lastRunAt";

    /// <summary>How many ended runs the expectation was computed from.</summary>
    public const string HistoryRuns = "historyRuns";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(Late, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether a run or fire waited past StartWithinSeconds to start; not measured when the evaluation states no start limit."),
        new EvaluationField(StartDelay, EvaluationValueKinds.ByName("Duration"), "time", "How long the run or fire that waited longest waited to start, or has waited; zero when none did."),
        new EvaluationField(Overrun, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether a running run has run past the expected run time; not measured for a schedule or with no run limit."),
        new EvaluationField(RunTime, EvaluationValueKinds.ByName("Duration"), "time", "How long the run that has run longest has run; zero when none runs; not measured for a schedule."),
        new EvaluationField(ExpectedRunTime, EvaluationValueKinds.ByName("Duration"), "time", "The run time expected: RunWithinSeconds, or computed from the history."),
        new EvaluationField(Missing, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether the window's last ended occurrence had no execution, or a due fire was not seen within StartWithinSeconds."),
        new EvaluationField(LastRunAt, EvaluationValueKinds.ByName("Moment"), "time", "When the newest run or fire was queued; not measured when there has been none."),
        new EvaluationField(HistoryRuns, EvaluationValueKinds.ByName("Count"), "runs", "How many ended runs the expected run time was computed from; zero for a Stated expectation."),
    ];

    private readonly IExpectationSource _source;
    private readonly IExecutionTracker _executions;
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="source">The expectation source its factory found for it.</param>
    /// <param name="executions">The executions contract it reads.</param>
    /// <param name="evaluations">Reads the DateWindow evaluation its window refers to.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionMonitorEvaluator(
        ExecutionMonitorEvaluationConfiguration configuration, IExpectationSource source, IExecutionTracker executions, IEvaluationConfigurationProvider evaluations, ILogger<ExecutionMonitorEvaluator> logger)
        : base(configuration, logger)
    {
        _source = source;
        _executions = executions;
        _evaluations = evaluations;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<Measurement>> Measure(IEvaluationSubject subject, CancellationToken cancellationToken = default)
    {
        if (ExecutionWatches.All().FirstOrDefault(option => string.Equals(option.Name, subject.SubjectType.Name, StringComparison.Ordinal)) is not { } watch)
        {
            return Result<Measurement>.Succeeded(Measurement.NotJudgedFor(
                NotJudgedReasons.ByName("SubjectNotJudged"), $"an ExecutionMonitor watches no {subject.SubjectType.Name}"));
        }

        var running = await _executions.Running(watch.ItemType, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!running.HasSucceeded(out var runningValue) || runningValue is not { } inFlight)
        {
            return running.PassUp<Measurement>();
        }

        var last = await _executions.Last(watch.ItemType, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!last.HasSucceeded(out var lastValue) || lastValue is not { } newest)
        {
            return last.PassUp<Measurement>();
        }

        var expected = await Expected(subject, watch, cancellationToken).ConfigureAwait(false);
        if (!expected.HasSucceeded(out var expectedValue) || expectedValue is not { } expectation)
        {
            return expected.PassUp<Measurement>();
        }

        if (expectation.TooShort)
        {
            EvaluationLog<EvaluatorBase<IEvaluationSubject, ExecutionMonitorEvaluationConfiguration>>.ExecutionHistoryTooShort(Logger, Configuration.Name, subject.Kind.Name, subject.SubjectId, expectation.Runs, expectation.Needed);
            return Result<Measurement>.Succeeded(Measurement.NotJudgedFor(
                NotJudgedReasons.ByName("HistoryTooShort"), $"{expectation.Runs} runs of {subject.Kind.Name} {subject.SubjectId} have ended; {expectation.Needed} are needed"));
        }

        var findings = new ExecutionFindings();
        if (newest.Found.Count > 0)
        {
            findings.Values[LastRunAt] = newest.Found[0].CreatedAt;
        }

        findings.Values[HistoryRuns] = (long)expectation.Runs;
        Overran(subject, watch, inFlight, expectation, findings);
        Waited(subject, watch, [.. inFlight.Concat(newest.Found).DistinctBy(item => item.Id)], findings);
        Due(subject, watch, [.. inFlight.Concat(newest.Found)], findings);
        var missed = await Windowed(subject, watch, inFlight, findings, cancellationToken).ConfigureAwait(false);
        if (!missed.IsSuccess)
        {
            return missed.PassUp<Measurement>();
        }

        EvaluationLog<EvaluatorBase<IEvaluationSubject, ExecutionMonitorEvaluationConfiguration>>.ExecutionMonitorMeasured(
            Logger, Configuration.Name, subject.Kind.Name, subject.SubjectId, inFlight.Count, findings.Flag(Late), findings.Flag(Overrun), findings.Flag(Missing), findings.Occurrence);
        return Result<Measurement>.Succeeded(Measurement.Of(findings.Values, findings.Occurrence));
    }

    private static string Moment(DateTimeOffset moment) => moment.ToString("O", CultureInfo.InvariantCulture);

    // The expected run time, from the source; a source that reads history reads the newest ended runs of the subject's executor.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionExpectation>> Expected(IEvaluationSubject subject, IExecutionWatch watch, CancellationToken cancellationToken)
    {
        if (!watch.JudgesRunTime || !_source.ReadsHistory)
        {
            return Result<ExecutionExpectation>.Succeeded(new ExecutionExpectation(watch.JudgesRunTime ? _source.Expected(Configuration, []) : null, 0, 0));
        }

        var ended = await _executions.NewestEnded(watch.ItemType, subject.SubjectId, _source.RunsRead(Configuration), cancellationToken).ConfigureAwait(false);
        if (!ended.HasSucceeded(out var endedValue) || endedValue is not { } runs)
        {
            return ended.PassUp<ExecutionExpectation>();
        }

        var runTimes = runs.SelectMany(run => run is { StartedAt: { } started, CompletedAt: { } completed } ? [completed - started] : Array.Empty<TimeSpan>()).ToList();
        var needed = _source.RunsNeeded(Configuration);
        return Result<ExecutionExpectation>.Succeeded(
            new ExecutionExpectation(runTimes.Count < needed ? null : _source.Expected(Configuration, runTimes), runTimes.Count, needed));
    }

    // The run that has run longest, against the expected run time.
    private static void Overran(IEvaluationSubject subject, IExecutionWatch watch, IReadOnlyList<IExecutionItem> inFlight, ExecutionExpectation expectation, ExecutionFindings findings)
    {
        if (!watch.JudgesRunTime)
        {
            return;
        }

        var runs = inFlight.SelectMany(item => item.StartedAt is { } started ? [(item.Id, RunTime: subject.At - started)] : Array.Empty<(Guid Id, TimeSpan RunTime)>()).ToList();
        (Guid Id, TimeSpan RunTime) longest = runs.Count > 0 ? runs.MaxBy(run => run.RunTime) : (Guid.Empty, TimeSpan.Zero);
        findings.Values[RunTime] = longest.RunTime;
        if (expectation.RunTime is not { } expected)
        {
            return;
        }

        findings.Values[ExpectedRunTime] = expected;
        findings.Values[Overrun] = runs.Count > 0 && longest.RunTime > expected;
        if (runs.Count > 0 && longest.RunTime > expected)
        {
            findings.Holds(longest.Id.ToString("D"));
        }
    }

    // The execution that waited longest to start: a run or fire still waiting has waited until the moment judged.
    private void Waited(IEvaluationSubject subject, IExecutionWatch watch, IReadOnlyList<IExecutionItem> executions, ExecutionFindings findings)
    {
        var waits = executions
            .SelectMany(item => watch.WaitedFrom(item) is { } from ? [(item.Id, Delay: (item.StartedAt is { } started ? started : subject.At) - from)] : Array.Empty<(Guid Id, TimeSpan Delay)>())
            .ToList();
        (Guid Id, TimeSpan Delay) longest = waits.Count > 0 ? waits.MaxBy(wait => wait.Delay) : (Guid.Empty, TimeSpan.Zero);
        findings.Values[StartDelay] = longest.Delay;
        if (Configuration.StartWithinSeconds is not { } seconds)
        {
            return;
        }

        var late = waits.Count > 0 && longest.Delay > TimeSpan.FromSeconds(seconds);
        findings.Values[Late] = late;
        if (late)
        {
            findings.Holds(longest.Id.ToString("D"));
        }
    }

    // A fire due by more than the start limit that was not seen: the subject reports the next fire after the newest one seen.
    // A due fire is seen once an execution waited from that due time or a later one: the engine writes the next due time only when a fire ends, so a fire still running
    // leaves the row on its own due time, and that is not a missing fire.
    private void Due(IEvaluationSubject subject, IExecutionWatch watch, IReadOnlyList<IExecutionItem> seen, ExecutionFindings findings)
    {
        if (watch.DueAt(subject) is not { } due || Configuration.StartWithinSeconds is not { } seconds)
        {
            return;
        }

        var missing = subject.At - due > TimeSpan.FromSeconds(seconds) && !seen.Any(item => watch.WaitedFrom(item) is { } from && from >= due);
        findings.Values[Missing] = missing;
        if (missing)
        {
            findings.Holds(Moment(due));
        }
    }

    // The window's last ended occurrence, and whether any execution of the subject was queued in it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Windowed(
        IEvaluationSubject subject, IExecutionWatch watch, IReadOnlyList<IExecutionItem> inFlight, ExecutionFindings findings, CancellationToken cancellationToken)
    {
        if (Configuration.WindowEvaluationId is not { } windowId)
        {
            return Result.Succeeded();
        }

        var window = await ExecutionMonitorChecks.Window(Configuration, windowId, _evaluations, Logger, cancellationToken).ConfigureAwait(false);
        if (!window.HasSucceeded(out var windowValue) || windowValue is not { } found)
        {
            return window.PassUp();
        }

        var ended = found.Kind.LastEnded(found.Configuration, subject.At, found.Zone, Logger);
        if (!ended.HasSucceeded(out var endedValue) || endedValue is not { } occurrences)
        {
            return ended.PassUp();
        }

        if (occurrences.Count == 0)
        {
            findings.Values.TryAdd(Missing, false);
            return Result.Succeeded();
        }

        var occurrence = occurrences[0];
        var done = await _executions.EndedBetween(watch.ItemType, subject.SubjectId, occurrence.Start, subject.At, cancellationToken).ConfigureAwait(false);
        if (!done.HasSucceeded(out var doneValue) || doneValue is not { } endedRuns)
        {
            return done.PassUp();
        }

        var none = !endedRuns.Concat(inFlight).Any(item => occurrence.Holds(item.CreatedAt));
        findings.Values[Missing] = none || findings.Flag(Missing) is true;
        if (none)
        {
            findings.Holds(Moment(occurrence.Start));
        }

        return Result.Succeeded();
    }
}
