using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The store of the holds and pauses policies keep open (FDW-9493), in OpsDb <c>ops.PolicyHold</c>.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPolicyHolds
{
    /// <summary>Opens a hold.</summary>
    /// <param name="request">The hold.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The hold opened.</returns>
    Task<Result<PolicyHold>> Open(PolicyHoldRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reads the holds open on a subject at a time: not released, and not past their end.</summary>
    /// <param name="tenantId">The tenant of the subject.</param>
    /// <param name="subjectKind">The kind of the subject.</param>
    /// <param name="subjectId">The subject.</param>
    /// <param name="at">The time the holds are read at.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The open holds; empty when none is.</returns>
    Task<Result<IReadOnlyList<PolicyHold>>> Active(Guid tenantId, string subjectKind, Guid subjectId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Reads every hold open at a time in the caller's reach.</summary>
    /// <param name="at">The time the holds are read at.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The open holds; empty when none is.</returns>
    Task<Result<IReadOnlyList<PolicyHold>>> Active(DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Releases every open hold of a policy in the caller's reach.</summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="releasedBy">Who releases them.</param>
    /// <param name="at">When.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many holds were released.</returns>
    Task<Result<int>> Release(Guid policyId, string releasedBy, DateTimeOffset at, CancellationToken cancellationToken = default);
}
