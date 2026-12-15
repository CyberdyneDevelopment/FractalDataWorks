using System;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A subject an ExecutionMonitor evaluation watches (FDW-9502): its Id in its domain table and the tenant it is judged under.</summary>
/// <param name="SubjectId">The pipeline's or schedule's Id.</param>
/// <param name="TenantId">The tenant of the evaluation's link to the subject.</param>
public sealed record WatchedSubject(Guid SubjectId, Guid TenantId);
