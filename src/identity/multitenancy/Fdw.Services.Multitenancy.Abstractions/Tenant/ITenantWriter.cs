using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// The write side of tenants (FDW-1578), beside the reads of <see cref="ITenantProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// It is the one way a tenant is made, with what the request asks to have made with it (<see cref="NewTenant.Parts"/>): its default organization, always, and its first
/// administrator. Who may make a tenant and what must be gone before one is deleted are the caller's to settle first; the writer refuses what would damage the tenants themselves: a
/// slug another tenant has, a change to a tenant that does not exist, and disabling or deleting the global tenant, which the platform
/// itself runs in.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITenantWriter
{
    /// <summary>Makes a tenant and what the request asks to have made with it: all of it or none.</summary>
    /// <param name="tenant">What the tenant is, and what is made with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new tenant's id, or the reason it was not made.</returns>
    Task<Result<Guid>> Create(NewTenant tenant, CancellationToken cancellationToken = default);

    /// <summary>Changes the parts of a tenant that the change states.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="change">What to change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the reason the tenant was not changed.</returns>
    Task<Result> Update(Guid tenantId, TenantChange change, CancellationToken cancellationToken = default);

    /// <summary>Removes a tenant.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the reason the tenant was not removed.</returns>
    Task<Result> Delete(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Marks a tenant deleted, or clears the mark, keeping every row it holds (FDW-1759).</summary>
    /// <remarks>
    /// A deleted tenant leaves every list and cannot be signed in to, but nothing it holds is touched, so it can be brought back. Only a
    /// disabled tenant can be marked deleted, so a delete is never one step from a working tenant; the global tenant never can. Clearing
    /// the mark leaves the tenant disabled: enabling it again is a separate change.
    /// </remarks>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="isDeleted">True to mark it deleted, false to clear the mark.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the reason the mark was not changed.</returns>
    Task<Result> SetDeleted(Guid tenantId, bool isDeleted, CancellationToken cancellationToken = default);
}
