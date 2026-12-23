using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

namespace Fdw.Testing.DataTests;

/// <summary>
/// Runs one scenario's steps in order. A step with no keyword or no executor is Undefined, one with two executors is Ambiguous, and one that
/// does not hold is Failed. Every step after the first that does not pass is Skipped.
/// </summary>
public static class DataTestScenarioRunner
{
    /// <summary>Runs a scenario.</summary>
    /// <param name="pickle">The scenario, or one Examples row of an outline.</param>
    /// <param name="context">What the steps read through.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The scenario's outcome and each step's. A scenario with no steps has no evidence.</returns>
    public static async Task<DataTestScenarioResult> Run(
        DataTestPickle pickle, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        DataTestRunLog.ScenarioStarted(context.Logger, pickle.Name, pickle.Steps.Count);
        var results = new List<DataTestStepResult>(pickle.Steps.Count);
        DataTestStepResult? stopped = null;
        var scenario = context.ForScenario();
        foreach (var step in pickle.Steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (stopped is not null)
            {
                results.Add(new DataTestStepResult(step, ScenarioOutcomes.Skipped, reason: null, context.Clock.GetUtcNow(), TimeSpan.Zero));
                continue;
            }

            var result = await Run(step, scenario, cancellationToken).ConfigureAwait(false);
            results.Add(result);
            if (result.Outcome.Id != ScenarioOutcomes.Passed.Id)
                stopped = result;
        }

        IScenarioOutcome outcome;
        if (stopped is not null)
            outcome = stopped.Outcome;
        else if (results.Count == 0)
            outcome = ScenarioOutcomes.NoEvidence;
        else
            outcome = ScenarioOutcomes.Passed;

        DataTestRunLog.ScenarioEnded(context.Logger, pickle.Name, outcome.Name);
        return new DataTestScenarioResult(pickle, outcome, results);
    }

    private static async Task<DataTestStepResult> Run(DataTestPickleStep step, DataTestRunContext context, CancellationToken cancellationToken)
    {
        if (step.Step is not { } typed)
            return new DataTestStepResult(step, ScenarioOutcomes.Undefined, step.Reason?.Message, context.Clock.GetUtcNow(), TimeSpan.Zero);

        var executors = DataTestStepExecutors.All().Where(executor => executor.StepType == typed.GetType()).ToList();
        if (executors.Count == 0)
            return new DataTestStepResult(
                step, ScenarioOutcomes.Undefined, DataTestRunLog.NoExecutor(context.Logger, typed.GetType().Name).Message,
                context.Clock.GetUtcNow(), TimeSpan.Zero);
        if (executors.Count > 1)
            return new DataTestStepResult(
                step, ScenarioOutcomes.Ambiguous,
                DataTestRunLog.SeveralExecutors(context.Logger, typed.GetType().Name, string.Join(", ", executors.Select(e => e.Name))).Message,
                context.Clock.GetUtcNow(), TimeSpan.Zero);

        var startedAt = context.Clock.GetUtcNow();
        var mark = context.Clock.GetTimestamp();
        var executed = await executors[0].Execute(typed, context, cancellationToken).ConfigureAwait(false);
        var duration = context.Clock.GetElapsedTime(mark);
        return executed.IsSuccess
            ? new DataTestStepResult(step, ScenarioOutcomes.Passed, reason: null, startedAt, duration)
            : new DataTestStepResult(step, ScenarioOutcomes.Failed, executed.CurrentMessage, startedAt, duration);
    }
}
