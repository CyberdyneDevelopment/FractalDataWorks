using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.DataTests.Runs;

/// <summary>One scenario of a data test run as the run record holds it.</summary>
/// <param name="Ordinal">Where the scenario is in the suite, counted from 0.</param>
/// <param name="Name">The scenario's name.</param>
/// <param name="State">Where the scenario is.</param>
/// <param name="Outcome">The Cucumber status, or why it has none; null until the scenario ends.</param>
/// <param name="Reason">Why the scenario did not pass; null when it passed or has not ended.</param>
/// <param name="StartedAt">When the scenario started; null for one that has not started or never ran.</param>
/// <param name="CompletedAt">When the scenario ended; null until it ends.</param>
/// <param name="Steps">Each step's outcome, in order; empty until the scenario ends, and for one that did not run to its end.</param>
public sealed record DataTestScenarioReport(
    int Ordinal,
    string Name,
    IExecutionStateType State,
    string? Outcome,
    string? Reason,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<DataTestStepReport> Steps);
