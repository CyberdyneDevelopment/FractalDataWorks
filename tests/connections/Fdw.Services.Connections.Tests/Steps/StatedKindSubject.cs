using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Services.Connections.Tests.Steps;

/// <summary>
/// A subject of the kind a scenario states (FDW-9589): the connection disabler reads only the kind, the name, the Id and the tenant of the subject, and the failed
/// connection from the firing's values, so the scenario fires on a connection, a pipeline or a schedule without the record each reports.
/// </summary>
/// <param name="KindName">The kind, an option of <see cref="EvaluationSubjectKinds"/>.</param>
/// <param name="Name">The subject name.</param>
/// <param name="SubjectId">The subject's Id.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
internal sealed record StatedKindSubject(string KindName, string Name, Guid SubjectId, Guid TenantId) : IEvaluationSubject
{
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName(KindName);

    public Guid? RunId => null;

    public DateTimeOffset At => DateTimeOffset.UnixEpoch;

    public IEvaluationSubjectType SubjectType => EvaluationSubjects.NotFound;

    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal);
}
