using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Operations.Policies;

/// <summary>One row of ops.PolicyHold (FDW-9493): a hold or a pause a policy keeps open. Property names match the column names exactly.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class PolicyHoldRow
{
    /// <summary>Gets or sets the hold's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant of the subject held.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the Id of the policy that opened the hold.</summary>
    public Guid PolicyId { get; set; }

    /// <summary>Gets or sets the kind of the subject held, an <c>EvaluationSubjectKinds</c> option.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the subject held.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets the evaluation whose rule fired.</summary>
    public string EvaluationName { get; set; } = string.Empty;

    /// <summary>Gets or sets when the hold began.</summary>
    public DateTimeOffset HeldFrom { get; set; }

    /// <summary>Gets or sets when the hold ends by itself; null holds until a person releases it.</summary>
    public DateTimeOffset? HeldUntil { get; set; }

    /// <summary>Gets or sets who released the hold.</summary>
    public string? ReleasedBy { get; set; }

    /// <summary>Gets or sets when the hold was released.</summary>
    public DateTimeOffset? ReleasedAt { get; set; }

    /// <summary>Gets or sets who opened the hold: the policy, on behalf of the evaluation that fired.</summary>
    public string OpenedBy { get; set; } = string.Empty;
}
