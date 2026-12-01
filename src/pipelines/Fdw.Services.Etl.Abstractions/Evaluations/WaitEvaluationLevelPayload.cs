using System.Diagnostics.CodeAnalysis;

namespace Fdw.Services.Etl.Abstractions.Evaluations;

/// <summary>
/// The level of evaluations on waiting pipeline runs the server, a pipeline or a schedule states, as the API states it (FDW-3161): its mode. The evaluations are attached to
/// the owner as evaluation types (PipelineWaits, ScheduleWaits, ServerWaits) through the evaluation routes (FDW-3975).
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class WaitEvaluationLevelPayload
{
    /// <summary>Gets or sets the mode: a name of the type collection <c>WaitEvaluationModes</c> (Inherit, Own or None).</summary>
    public string? Mode { get; set; }
}
