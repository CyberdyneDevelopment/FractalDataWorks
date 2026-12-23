using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.DataTests.Runs;

/// <summary>A data test run as the run record holds it.</summary>
/// <param name="ExecutionId">The run's execution item.</param>
/// <param name="SuiteName">The suite that was run.</param>
/// <param name="State">Where the run is.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="CompletedAt">When the run ended; null while it runs.</param>
/// <param name="ResultMessage">Why the run failed or was cancelled; null while it runs and when every scenario passed.</param>
/// <param name="Scenarios">The scenarios recorded so far, in the suite's order.</param>
public sealed record DataTestRunReport(
    Guid ExecutionId,
    string SuiteName,
    IExecutionStateType State,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? ResultMessage,
    IReadOnlyList<DataTestScenarioReport> Scenarios);
