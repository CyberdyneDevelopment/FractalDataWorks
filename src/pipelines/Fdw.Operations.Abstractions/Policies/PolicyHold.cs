using System;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A hold or pause a policy keeps open (FDW-9493): new runs or fires of the subject are refused while it is open.</summary>
/// <param name="Id">The hold's Id.</param>
/// <param name="TenantId">The tenant of the subject.</param>
/// <param name="PolicyId">The policy that opened it.</param>
/// <param name="SubjectKind">The kind of the subject held (an option name of <c>EvaluationSubjectKinds</c>).</param>
/// <param name="SubjectId">The subject held.</param>
/// <param name="EvaluationName">The evaluation whose rule fired.</param>
/// <param name="HeldFrom">When it opened.</param>
/// <param name="HeldUntil">When it ends by itself; none for a hold until released.</param>
/// <param name="ReleasedBy">Who released it; none while open.</param>
/// <param name="ReleasedAt">When it was released; none while open.</param>
/// <param name="OpenedBy">The evaluation run that opened it, as the evaluator states it.</param>
public sealed record PolicyHold(
    Guid Id, Guid TenantId, Guid PolicyId, string SubjectKind, Guid SubjectId, string EvaluationName, DateTimeOffset HeldFrom, DateTimeOffset? HeldUntil,
    string? ReleasedBy, DateTimeOffset? ReleasedAt, string OpenedBy);
