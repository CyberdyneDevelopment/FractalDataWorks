using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>Answers whether a person may act in a tenant, or in an organization of a tenant (FDW-9988).</summary>
/// <remarks>
/// Scoped, like the reads it makes. Memberships and organization access are read on every call and never kept: a membership removed a moment ago is a revoked one.
/// A failure means the question could not be answered, which is not the same as answering no.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITenantAccess
{
    /// <summary>Answers whether a person may act in a tenant: the tenant exists and is active, and the person is a member of it, or of the global tenant.</summary>
    /// <param name="tenantId">The tenant asked for.</param>
    /// <param name="userId">The person, as the Guid text of their id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>True when the person may act there, false when they may not, or a failure when the question could not be answered.</returns>
    Task<Result<bool>> ValidateTenantAccess(Guid tenantId, string userId, CancellationToken ct = default);

    /// <summary>
    /// Answers whether a person may act in a department (organization) of a tenant (FDW-1802): the department exists, belongs to that tenant, is active, and the person
    /// holds access in it.
    /// </summary>
    /// <param name="tenantId">The tenant the token is for.</param>
    /// <param name="organizationId">The department asked for.</param>
    /// <param name="userId">The person, as the Guid text of their id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>True when the person may act there, false when they may not, or a failure when the question could not be answered.</returns>
    Task<Result<bool>> ValidateOrganizationAccess(Guid tenantId, Guid organizationId, string userId, CancellationToken ct = default);
}
