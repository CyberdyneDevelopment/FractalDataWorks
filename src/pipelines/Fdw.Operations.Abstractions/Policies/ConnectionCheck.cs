using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>An attempt to connect through a connection. The subject of the <c>ConnectionCheck</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="Succeeded">Whether the attempt connected.</param>
/// <param name="Latency">How long the probe took; null when the attempt never reached a probe (the connection could not be built), which is no measurement and never zero (FDW-9498).</param>
public sealed record ConnectionCheck(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    bool Succeeded,
    TimeSpan? Latency) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("Connection");

    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("ConnectionCheck");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["succeeded"] = Succeeded,
            ["latency"] = Latency,
        };
}
