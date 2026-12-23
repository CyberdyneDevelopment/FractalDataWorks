namespace Fdw.Testing.Results.Abstractions;

/// <summary>A scenario of a run with its stable place (FDW-9685): its feature file made repo-relative, and the key a store finds it by from run to run.</summary>
public sealed class PlacedScenario
{
    /// <summary>Gets the scenario as the result file says it went.</summary>
    public required ScenarioReading Reading { get; init; }

    /// <summary>Gets its feature file, repo-relative with forward slashes (Features/Add.feature), whatever form the runner wrote it in.</summary>
    public required string FeaturePath { get; init; }

    /// <summary>
    /// Gets its place hashed: SHA-256, lower-case hex, of the feature path, the scenario's name as the file writes it, and for an Outline row
    /// its Examples table and row ordinals, joined by line feeds. The same scenario has the same key in every run of every runner.
    /// </summary>
    public required string PlaceKey { get; init; }
}
