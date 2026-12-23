using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Testing.DataTests;

namespace Fdw.Services.DataTests.Runs;

/// <summary>A finished run of a suite.</summary>
public sealed class DataTestRun
{
    /// <summary>Initializes a new instance of the <see cref="DataTestRun"/> class.</summary>
    /// <param name="executionId">The run's execution item.</param>
    /// <param name="state">How the run ended.</param>
    /// <param name="scenarios">The results of the scenarios that ran to their end, in the order of the text.</param>
    public DataTestRun(Guid executionId, IExecutionStateType state, IReadOnlyList<DataTestScenarioResult> scenarios)
    {
        ExecutionId = executionId;
        State = state;
        Scenarios = scenarios;
    }

    /// <summary>Gets the run's execution item.</summary>
    public Guid ExecutionId { get; }

    /// <summary>Gets how the run ended.</summary>
    public IExecutionStateType State { get; }

    /// <summary>Gets the results of the scenarios that ran to their end.</summary>
    public IReadOnlyList<DataTestScenarioResult> Scenarios { get; }
}
