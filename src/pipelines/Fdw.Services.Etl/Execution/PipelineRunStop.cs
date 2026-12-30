using Fdw.Services.Etl.Abstractions.Execution;

namespace Fdw.Services.Etl.Execution;

/// <summary>The stop of a running run (FDW-10521).</summary>
/// <param name="Outcome">The outcome the run ends with.</param>
/// <param name="Reason">The reason.</param>
internal sealed record PipelineRunStop(IPipelineRunOutcome Outcome, string Reason);
