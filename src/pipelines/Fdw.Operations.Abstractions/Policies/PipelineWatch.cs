using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A pipeline watched between its runs. The subject of the <c>PipelineWatch</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="LastRunAt">When the newest run of the pipeline started; absent when it has never run.</param>
/// <param name="RunningRuns">How many runs of the pipeline are running.</param>
/// <param name="LongestRunning">How long the run that has run longest has run; zero when none is running.</param>
/// <param name="QueuedRuns">How many runs of the pipeline are waiting to start.</param>
/// <param name="LongestQueued">How long the run that has waited longest has waited; zero when none is waiting.</param>
public sealed record PipelineWatch(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    DateTimeOffset? LastRunAt,
    long RunningRuns,
    TimeSpan LongestRunning,
    long QueuedRuns,
    TimeSpan LongestQueued) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("Pipeline");

    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("PipelineWatch");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["lastRunAt"] = LastRunAt,
            ["runningRuns"] = RunningRuns,
            ["longestRunning"] = LongestRunning,
            ["queuedRuns"] = QueuedRuns,
            ["longestQueued"] = LongestQueued,
        };
}
