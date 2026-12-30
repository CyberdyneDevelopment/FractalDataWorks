using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A schedule watched between its fires. The subject of the <c>ScheduleWatch</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="NextFireAt">When the schedule fires next; absent when it fires no more.</param>
/// <param name="LastFireAt">When the schedule last fired; absent when it has never fired.</param>
/// <param name="FiresMissed">How many fires were due and not seen: the scheduling engine states only its next due time, so a sweep counts 0 or 1 (FDW-9502).</param>
public sealed record ScheduleWatch(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    DateTimeOffset? NextFireAt,
    DateTimeOffset? LastFireAt,
    long FiresMissed) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("Schedule");

    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("ScheduleWatch");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["nextFireAt"] = NextFireAt,
            ["lastFireAt"] = LastFireAt,
            ["firesMissed"] = FiresMissed,
        };
}
