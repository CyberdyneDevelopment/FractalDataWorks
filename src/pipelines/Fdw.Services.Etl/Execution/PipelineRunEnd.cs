using System;

namespace Fdw.Services.Etl.Execution;

/// <summary>How a pipeline run ended, as its end records it (FDW-9639): its outcome, its figures and the moment it ended, taken when the run ended.</summary>
/// <param name="ExecutionId">The run.</param>
/// <param name="Success">Whether the run succeeded.</param>
/// <param name="ResultCode">The code the run ended with.</param>
/// <param name="ResultMessage">The message the run ended with; none for a run that succeeded.</param>
/// <param name="RecordsExtracted">The rows the run read.</param>
/// <param name="RecordsLoaded">The rows the run wrote.</param>
/// <param name="RecordsFailed">The rows the run rejected.</param>
/// <param name="DurationMs">How long the run took, in milliseconds.</param>
/// <param name="CompletedAt">The moment the run ended.</param>
internal sealed record PipelineRunEnd(
    Guid ExecutionId, bool Success, string? ResultCode, string? ResultMessage, long RecordsExtracted, long RecordsLoaded, long RecordsFailed, long DurationMs,
    DateTimeOffset CompletedAt);
