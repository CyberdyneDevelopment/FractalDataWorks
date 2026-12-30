using System;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>A hold or a pause a policy keeps open (FDW-9493).</summary>
public sealed class PolicyHoldResponse
{
    /// <summary>Gets or sets the hold's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the policy that opened it.</summary>
    public Guid PolicyId { get; set; }

    /// <summary>Gets or sets the kind of subject it holds.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject it holds.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets the evaluation whose rule opened it.</summary>
    public string EvaluationName { get; set; } = string.Empty;

    /// <summary>Gets or sets when it was opened.</summary>
    public DateTimeOffset HeldFrom { get; set; }

    /// <summary>Gets or sets when it ends; none for a hold that lasts until it is released.</summary>
    public DateTimeOffset? HeldUntil { get; set; }

    /// <summary>The response of a hold.</summary>
    /// <param name="hold">The hold.</param>
    /// <returns>The response.</returns>
    public static PolicyHoldResponse Of(PolicyHold hold) => new()
    {
        Id = hold.Id,
        PolicyId = hold.PolicyId,
        SubjectKind = hold.SubjectKind,
        SubjectId = hold.SubjectId,
        EvaluationName = hold.EvaluationName,
        HeldFrom = hold.HeldFrom,
        HeldUntil = hold.HeldUntil,
    };
}
