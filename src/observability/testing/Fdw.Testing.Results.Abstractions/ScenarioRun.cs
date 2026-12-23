using System.Collections.Generic;

namespace Fdw.Testing.Results.Abstractions;

/// <summary>
/// A run's reading with each scenario placed (FDW-9685): what an <see cref="IScenarioResultStore{TContext}"/> is handed to keep. It knows no
/// company, item, table or endpoint; who ran it and where it is kept are the store's context.
/// </summary>
public sealed class ScenarioRun
{
    /// <summary>Gets the words of the format the file was read in (cucumber-messages).</summary>
    public required string Format { get; init; }

    /// <summary>Gets the run as its file says it went: the formatter, the protocol version and the run-level hooks that failed.</summary>
    public required RunReading Reading { get; init; }

    /// <summary>Gets each scenario with its place, in the order the file declares them: one for each of <see cref="RunReading.Scenarios"/>.</summary>
    public required IReadOnlyList<PlacedScenario> Scenarios { get; init; }
}
