using System;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

namespace Fdw.Testing.DataTests;

/// <summary>How one step of a scenario ended.</summary>
public sealed class DataTestStepResult
{
    /// <summary>Initializes a new instance of the <see cref="DataTestStepResult"/> class.</summary>
    /// <param name="step">The step.</param>
    /// <param name="outcome">How it ended.</param>
    /// <param name="reason">Why it did not pass; null for a step that passed or was skipped.</param>
    /// <param name="startedAt">When the run reached the step.</param>
    /// <param name="duration">How long the step ran; zero for a step that did not run.</param>
    public DataTestStepResult(DataTestPickleStep step, IScenarioOutcome outcome, string? reason, DateTimeOffset startedAt, TimeSpan duration)
    {
        Step = step;
        Outcome = outcome;
        Reason = reason;
        StartedAt = startedAt;
        Duration = duration;
    }

    /// <summary>Initializes a new instance of the <see cref="DataTestStepResult"/> class for a step that ran.</summary>
    /// <param name="step">The step.</param>
    /// <param name="executed">The step's own result: Passed for a success, Failed with its reason for anything else.</param>
    /// <param name="startedAt">When the run reached the step.</param>
    /// <param name="duration">How long the step ran.</param>
    public DataTestStepResult(DataTestPickleStep step, Result executed, DateTimeOffset startedAt, TimeSpan duration)
        : this(
            step,
            executed.IsSuccess ? ScenarioOutcomes.Passed : ScenarioOutcomes.Failed,
            executed.IsSuccess ? null : executed.CurrentMessage,
            startedAt,
            duration)
    {
    }

    /// <summary>Gets the step.</summary>
    public DataTestPickleStep Step { get; }

    /// <summary>Gets how the step ended.</summary>
    public IScenarioOutcome Outcome { get; }

    /// <summary>Gets why the step did not pass; null for a step that passed or was skipped.</summary>
    public string? Reason { get; }

    /// <summary>Gets when the run reached the step.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>Gets how long the step ran; zero for a step that did not run.</summary>
    public TimeSpan Duration { get; }
}
