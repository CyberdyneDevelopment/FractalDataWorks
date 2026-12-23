using System.Collections.Generic;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

namespace Fdw.Testing.Results.Abstractions;

/// <summary>One scenario of a run, as its result file says it went (FDW-9685, from TechCom's TC-1559).</summary>
/// <remarks>
/// It is the same scenario from run to run by its place in its feature file: the file, the scenario's name as the file writes it, and for an
/// Outline row the ordinal of its Examples table and of its row. Ids a formatter gives are not stable between runs and are not kept.
/// </remarks>
public sealed class ScenarioReading
{
    /// <summary>Gets the feature file the scenario is in, as the run writes it (made repo-relative only when the run is placed: <see cref="PlacedScenario.FeaturePath"/>).</summary>
    public required string FeatureUri { get; init; }

    /// <summary>Gets the scenario's name as the feature file writes it, placeholders and all.</summary>
    public required string Scenario { get; init; }

    /// <summary>Gets which Examples table of an Outline the row is in, from 1; none for a plain scenario.</summary>
    public int? ExamplesOrdinal { get; init; }

    /// <summary>Gets which row of that table it is, from 1; none for a plain scenario.</summary>
    public int? RowOrdinal { get; init; }

    /// <summary>Gets the name the run gave it, an Outline row's values filled in.</summary>
    public required string Name { get; init; }

    /// <summary>Gets its tags, inherited ones included, each with its leading @.</summary>
    public required IReadOnlyList<string> Tags { get; init; }

    /// <summary>Gets what its run came to.</summary>
    public required IScenarioOutcome Outcome { get; init; }

    /// <summary>Gets the first step or hook of its last attempt that came to <see cref="Outcome"/>; none when it passed or there is no evidence.</summary>
    public string? DecidingStep { get; init; }

    /// <summary>Gets that step's message as the run gave it (a test framework's own marker taken off); none when it gave none.</summary>
    public string? Message { get; init; }

    /// <summary>Gets how many steps the scenario has, its hooks left out.</summary>
    public required int StepsWritten { get; init; }
}
