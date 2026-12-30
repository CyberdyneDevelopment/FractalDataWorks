using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The runs waiting to start, when a new run asks to be admitted. The subject of the <c>RunQueue</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="Kind">Where the evaluations judged are attached: Pipeline or Schedule or Server.</param>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="WaitingRuns">How many runs are waiting to start where the evaluation is attached.</param>
public sealed record RunQueue(
    IEvaluationSubjectKind Kind,
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    long WaitingRuns) : IEvaluationSubject
{
    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("RunQueue");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["waitingRuns"] = WaitingRuns,
        };
}
