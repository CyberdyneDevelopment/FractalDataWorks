using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A fire of a schedule, when it starts or fails to start a run. The subject of the <c>ScheduleFire</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="Kind">Where the evaluations judged are attached: Schedule or Server.</param>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="ScheduledAt">When the schedule was due to fire.</param>
/// <param name="TriggeredAt">When the fire was made.</param>
/// <param name="Started">Whether the fire started a run.</param>
/// <param name="ConsecutiveFailures">How many fires of the schedule in a row failed to start a run, this one counted.</param>
public sealed record ScheduleFireAttempt(
    IEvaluationSubjectKind Kind,
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    DateTimeOffset ScheduledAt,
    DateTimeOffset TriggeredAt,
    bool Started,
    long ConsecutiveFailures) : IEvaluationSubject
{
    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("ScheduleFire");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["scheduledAt"] = ScheduledAt,
            ["triggeredAt"] = TriggeredAt,
            ["started"] = Started,
            ["consecutiveFailures"] = ConsecutiveFailures,
        };
}
