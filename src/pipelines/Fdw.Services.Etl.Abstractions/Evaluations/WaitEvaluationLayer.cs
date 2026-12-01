using Fdw.Services.Etl.Abstractions.OptionTypes;

namespace Fdw.Services.Etl.Abstractions.Evaluations;

/// <summary>
/// What one level (the server, a pipeline or a schedule) states about evaluations on waiting runs (FDW-3161): its mode. The evaluations themselves are attached to the owner
/// as evaluation types (PipelineWaits, ScheduleWaits, ServerWaits; FDW-3975); the mode says which owner's attached evaluations apply to a run.
/// </summary>
/// <param name="Owner">Who the level is: the server, or a pipeline or a schedule by name.</param>
/// <param name="Mode">Whether the level inherits, applies the evaluations attached to its owner, or applies none.</param>
public sealed record WaitEvaluationLayer(string Owner, IWaitEvaluationMode Mode);
