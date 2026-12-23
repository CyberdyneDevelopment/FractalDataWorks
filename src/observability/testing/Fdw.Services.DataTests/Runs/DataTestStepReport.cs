using System;

namespace Fdw.Services.DataTests.Runs;

/// <summary>One step of a scenario as the run record holds it.</summary>
/// <param name="Ordinal">Where the step is in the scenario, counted from 0.</param>
/// <param name="Text">The step's text.</param>
/// <param name="Outcome">The Cucumber status of the step.</param>
/// <param name="Reason">Why the step did not pass; null when it passed or was skipped.</param>
/// <param name="StartedAt">When the run reached the step; null for a run recorded without times.</param>
/// <param name="Duration">How long the step ran, zero for one that did not run; null for a run recorded without times.</param>
public sealed record DataTestStepReport(int Ordinal, string Text, string? Outcome, string? Reason, DateTimeOffset? StartedAt, TimeSpan? Duration);
