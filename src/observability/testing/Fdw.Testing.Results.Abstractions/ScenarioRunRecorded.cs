using System;

namespace Fdw.Testing.Results.Abstractions;

/// <summary>What a store kept of a run (FDW-9685).</summary>
public sealed class ScenarioRunRecorded
{
    /// <summary>Gets the run's id in the store.</summary>
    public required Guid RunId { get; init; }

    /// <summary>Gets how many scenarios the run had.</summary>
    public required int Scenarios { get; init; }

    /// <summary>Gets how many of them the store had not seen before, by their place key.</summary>
    public required int NewScenarios { get; init; }

    /// <summary>Gets how many results it kept: one for each scenario of the run.</summary>
    public required int Results { get; init; }

    /// <summary>Gets how many tags it kept with those results.</summary>
    public required int Tags { get; init; }
}
