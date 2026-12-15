using System;

namespace Fdw.Operations;

/// <summary>One subject an evaluation is attached to, with the tenant its link row belongs to (FDW-9502): a sweep judges the subject under that tenant.</summary>
/// <param name="SubjectId">The subject's Id in its domain table.</param>
/// <param name="TenantId">The tenant of the link row; null only on a row written without one, which a reader refuses.</param>
public sealed record EvaluationSubjectLink(Guid SubjectId, Guid? TenantId);
