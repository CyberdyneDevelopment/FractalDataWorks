using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// Reads whole tenants: the configured record with its theme, its features, its roles and what its implementation means (FDW-9988). Whether a person may act in a
/// tenant is <see cref="ITenantAccess"/>; tenants are written through the tenant domain.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITenantProvider
{
    /// <summary>Gets a tenant by its id.</summary>
    /// <param name="tenantId">The tenant's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The tenant, or a failure when there is none or it could not be read.</returns>
    Task<Result<ITenant>> Get(Guid tenantId, CancellationToken ct = default);

    /// <summary>Gets a tenant by its name or its slug, in one search.</summary>
    /// <param name="nameOrSlug">The tenant's name or its slug.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The tenant, or a failure when there is none, when more than one matches, or when it could not be read.</returns>
    Task<Result<ITenant>> Get(string nameOrSlug, CancellationToken ct = default);

    /// <summary>Gets every tenant that is not deleted, the inactive ones included.</summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The tenants, or a failure when they could not be read.</returns>
    Task<Result<IEnumerable<ITenant>>> Get(CancellationToken ct = default);

    /// <summary>
    /// Gets the tenants that have been deleted. Every other read leaves them out; this is the one read that lists them, so a deleted
    /// tenant can be found to restore (FDW-2891).
    /// </summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The deleted tenants, or a failure when they could not be read.</returns>
    Task<Result<IEnumerable<ITenant>>> GetDeleted(CancellationToken ct = default);
}
