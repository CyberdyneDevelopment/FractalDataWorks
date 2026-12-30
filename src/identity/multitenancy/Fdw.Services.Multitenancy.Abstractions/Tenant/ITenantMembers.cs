using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The people who have access through a tenant or an organization.</summary>
public interface ITenantMembers
{
    /// <summary>Reads the ids of the tenant's members.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each member's id once, or why they could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<Guid>>> OfTenant(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Reads the ids of the people who have access to an organization.</summary>
    /// <param name="tenantId">The organization's tenant.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each person's id once, or why they could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<Guid>>> OfOrganization(Guid tenantId, Guid organizationId, CancellationToken cancellationToken = default);
}
