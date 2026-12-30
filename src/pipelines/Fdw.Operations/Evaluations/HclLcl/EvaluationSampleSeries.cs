using System;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>The samples one evaluation keeps of one fact on one subject of a tenant (FDW-9501).</summary>
/// <param name="TenantId">The subject's tenant, which every read keeps to.</param>
/// <param name="EvaluationId">The evaluation.</param>
/// <param name="SubjectKind">The kind of subject.</param>
/// <param name="SubjectId">The subject.</param>
/// <param name="Fact">The fact measured.</param>
public sealed record EvaluationSampleSeries(Guid TenantId, Guid EvaluationId, string SubjectKind, Guid SubjectId, string Fact);
