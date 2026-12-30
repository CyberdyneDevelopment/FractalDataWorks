using System.Collections.Generic;

namespace Fdw.Testing.Results.Abstractions;

/// <summary>What a run's result file says, read whole (FDW-9685, from TechCom's TC-1559): who wrote it, each scenario's outcome, and the run-level hooks that failed.</summary>
public sealed class RunReading
{
    /// <summary>Gets the formatter that wrote the file and its version, as the file gives them (Reqnroll 3.3.4), so a change of formatter is seen beside its results.</summary>
    public required string Implementation { get; init; }

    /// <summary>Gets the version of the message protocol the file is written in.</summary>
    public required string ProtocolVersion { get; init; }

    /// <summary>Gets each scenario of the run, one an Outline row, in the order the file declares them.</summary>
    public required IReadOnlyList<ScenarioReading> Scenarios { get; init; }

    /// <summary>Gets each run-level hook that failed, given with its reason: it belongs to the run and to no scenario.</summary>
    public required IReadOnlyList<string> FailedRunHooks { get; init; }
}
