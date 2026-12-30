using System;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A hold a policy opens when its rule fires (FDW-9493).</summary>
/// <param name="TenantId">The tenant of the subject.</param>
/// <param name="PolicyId">The policy that opens it.</param>
/// <param name="SubjectKind">The kind of the subject held.</param>
/// <param name="SubjectId">The subject held.</param>
/// <param name="EvaluationName">The evaluation whose rule fired.</param>
/// <param name="HeldFrom">When it opens.</param>
/// <param name="HeldUntil">When it ends by itself; none for a hold until released.</param>
/// <param name="OpenedBy">The evaluation run that opens it.</param>
public sealed record PolicyHoldRequest(
    Guid TenantId, Guid PolicyId, string SubjectKind, Guid SubjectId, string EvaluationName, DateTimeOffset HeldFrom, DateTimeOffset? HeldUntil, string OpenedBy);
