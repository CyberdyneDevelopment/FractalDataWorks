using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A run of a pipeline, when it ends. The subject of the <c>PipelineRun</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="RunId">The run the facts were measured in.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="Outcome">The status the run ended with, the name of a WorkflowExecutionStatuses option.</param>
/// <param name="QueuedAt">When the run was queued; absent for a run that was never queued.</param>
/// <param name="StartedAt">When the run started; absent for a run that never started.</param>
/// <param name="CompletedAt">When the run ended; absent for a run that has not ended.</param>
/// <param name="RunTime">How long the run ran, from its start to its end; absent when the run's records do not hold it.</param>
/// <param name="RecordsExtracted">The rows the run read from its sources; absent when the run's records do not hold it.</param>
/// <param name="RecordsTransformed">The rows the run transformed; absent when the run's records do not hold it.</param>
/// <param name="RecordsLoaded">The rows the run wrote to its destinations; absent when the run's records do not hold it.</param>
/// <param name="RecordsFailed">The rows the run could not load; absent when the run's records do not hold it.</param>
/// <param name="ScheduleName">The schedule whose fire started the run; empty for a run no schedule started.</param>
public sealed record PipelineRun(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    Guid? RunId,
    DateTimeOffset At,
    string Outcome,
    DateTimeOffset? QueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    TimeSpan? RunTime,
    long? RecordsExtracted,
    long? RecordsTransformed,
    long? RecordsLoaded,
    long? RecordsFailed,
    string ScheduleName) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("Pipeline");

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("PipelineRun");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["outcome"] = Outcome,
            ["queuedAt"] = QueuedAt,
            ["startedAt"] = StartedAt,
            ["completedAt"] = CompletedAt,
            ["runTime"] = RunTime,
            ["recordsExtracted"] = RecordsExtracted,
            ["recordsTransformed"] = RecordsTransformed,
            ["recordsLoaded"] = RecordsLoaded,
            ["recordsFailed"] = RecordsFailed,
            ["scheduleName"] = ScheduleName,
        };
}
