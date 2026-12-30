using System.Collections.Generic;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

namespace Fdw.Testing.DataTests;

/// <summary>How one scenario, or one Examples row of an outline, ended.</summary>
public sealed class DataTestScenarioResult
{
    /// <summary>Initializes a new instance of the <see cref="DataTestScenarioResult"/> class.</summary>
    /// <param name="pickle">The scenario run.</param>
    /// <param name="outcome">How it ended.</param>
    /// <param name="steps">How each of its steps ended, in order.</param>
    public DataTestScenarioResult(DataTestPickle pickle, IScenarioOutcome outcome, IReadOnlyList<DataTestStepResult> steps)
    {
        Pickle = pickle;
        Outcome = outcome;
        Steps = steps;
    }

    /// <summary>Gets the scenario run.</summary>
    public DataTestPickle Pickle { get; }

    /// <summary>Gets how the scenario ended: the outcome of the first step that did not pass.</summary>
    public IScenarioOutcome Outcome { get; }

    /// <summary>Gets how each step ended, in order.</summary>
    public IReadOnlyList<DataTestStepResult> Steps { get; }
}
