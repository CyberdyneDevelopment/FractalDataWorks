using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// The retention policies of an organization: one per document type (FDW-1575).
/// </summary>
/// <remarks>
/// Who may read or set a policy is settled inside the service: the caller holds <c>retention:read</c> or <c>retention:write</c> for the
/// organization, at its scope or above. A policy names a document type and the field its period counts from; it never names the
/// application's document store.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRetentionPolicies
{
    /// <summary>Reads every policy of an organization.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The organization's policies, one per document type.</returns>
    Task<Result<IReadOnlyList<RetentionPolicy>>> List(Guid organizationId, CancellationToken cancellationToken = default);

    /// <summary>Sets the policy of a document type, replacing the one it had.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="policy">The policy to set.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The policy as it now stands, or a bad-request failure when the period is empty or negative or a name is blank.</returns>
    Task<Result<RetentionPolicy>> Set(Guid organizationId, NewRetentionPolicy policy, CancellationToken cancellationToken = default);

    /// <summary>Removes the policy of a document type.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="documentType">The document type whose policy is removed.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or a not-found failure when the organization has no policy for that type.</returns>
    Task<Result> Remove(Guid organizationId, string documentType, CancellationToken cancellationToken = default);
}
