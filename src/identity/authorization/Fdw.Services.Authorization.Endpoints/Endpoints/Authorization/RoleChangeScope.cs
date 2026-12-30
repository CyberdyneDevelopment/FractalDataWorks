using System;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Decides whose role it is the caller changes, for every route that changes a role as a whole (FDW-8504): one rule, so setting a role's
/// permissions and deleting it refuse the same callers.
/// </summary>
/// <remarks>
/// <para>
/// A role's grants count only when they are owned by the role's own tenant (see <c>RoleOwnedGrants</c>), and a role shared by every tenant
/// grants the same in every tenant. So changing a shared role is a platform decision: only a platform administrator may make it. A tenant's
/// own role is changed only while acting in that tenant. A role with no owning tenant recorded is refused outright: there is no tenant its
/// change could be written for, and none is assumed.
/// </para>
/// <para>
/// A route asks this before it ends anyone's sign-ins: the row policy refuses the same write later, after those sign-ins were ended for
/// nothing.
/// </para>
/// </remarks>
internal static class RoleChangeScope
{
    /// <summary>The tenant that owns the role, when the caller may change it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="role">The role.</param>
    /// <param name="platformAdministrator">Whether the caller administers the platform.</param>
    /// <param name="actingTenant">The tenant the caller acts in; null when it acts in none.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="notRecorded">The refusal of a role that records no tenant, in the route's own words.</param>
    /// <param name="shared">The refusal of a shared role changed by a caller who is not a platform administrator.</param>
    /// <param name="otherTenant">The refusal of a tenant's role changed from another tenant.</param>
    /// <returns>The owning tenant; otherwise the refusal the route gave.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result<Guid> Owner<TOwner>(
        IRoleImplementationConfiguration role,
        bool platformAdministrator,
        Guid? actingTenant,
        ILogger<TOwner> logger,
        Func<IGenericMessage> notRecorded,
        Func<IGenericMessage> shared,
        Func<IGenericMessage> otherTenant)
    {
        if (role.TenantId is not { } owner)
        {
            AuthorizationEndpointLog<TOwner>.RoleTenantNotRecorded(logger, role.Name);
            return Failure.From(notRecorded());
        }

        if (!role.IsTenantScoped)
        {
            if (platformAdministrator)
                return Result<Guid>.Succeeded(owner);

            AuthorizationEndpointLog<TOwner>.SharedRoleChangeRefused(logger, role.Name);
            return Failure.From(shared());
        }

        if (actingTenant == owner)
            return Result<Guid>.Succeeded(owner);

        AuthorizationEndpointLog<TOwner>.TenantRoleChangeRefused(logger, role.Name, owner.ToString("D"),
            actingTenant is { } acting ? acting.ToString("D") : "(none)");
        return Failure.From(otherTenant());
    }
}
