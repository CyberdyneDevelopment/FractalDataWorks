namespace Fdw.Services.Etl.Execution.AtOnceRecovery;

/// <summary>The pipeline of a half-done run (FDW-10862).</summary>
/// <param name="HalfDoneRule">The pipeline's half-done rule, or null when it has none.</param>
internal sealed record HalfDonePipeline(string? HalfDoneRule);
