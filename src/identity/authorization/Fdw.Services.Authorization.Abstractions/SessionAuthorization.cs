using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Authorization.Abstractions;

/// <summary>
/// The one answer to "what does a person hold when they act in a tenant": the roles they hold in that tenant and, for a current member of the global tenant acting in another tenant,
/// also the roles they hold in the global tenant (FDW-825). A token that is issued and a run that acts as a person both ask it, so a run is never judged by less, or by more, than the
/// person's own session carries.
/// </summary>
/// <remarks>
/// <para>
/// Everything is read when it is asked and nothing is kept: a membership of the global tenant that was removed, or a role taken away in it, counts no more at the next question. A read that
/// fails is a failure and never an answer of less.
/// </para>
/// <para>
/// Ask it in the system context, as issuing a token does: the row policy of the tenants shows a session in one tenant only that tenant, and the global tenant would look absent.
/// </para>
/// </remarks>
public static class SessionAuthorization
{
    /// <summary>Reads what a person holds when they act in a tenant.</summary>
    /// <param name="permissions">Reads what a person holds in one tenant.</param>
    /// <param name="tenants">Supplies the tenants, of which one is the global tenant.</param>
    /// <param name="access">Says whether the person is a current member of the global tenant.</param>
    /// <param name="personId">The person.</param>
    /// <param name="tenantId">The tenant they act in.</param>
    /// <param name="organizationId">The organization they act in, or null for none. The roles of the global tenant take none.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The permissions and roles, true until the earliest end of an assignment that counted; or the failure of a read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<EffectiveAuthorization>> Held(
        IUserPermissions permissions, ITenantProvider tenants, ITenantAccess access, Guid personId, Guid tenantId, Guid? organizationId, CancellationToken cancellationToken = default)
    {
        var person = personId.ToString();
        var inTenant = await permissions.Get(person, tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (!inTenant.HasSucceeded(out var held) || held is null)
        {
            return inTenant;
        }

        var all = await tenants.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var known) || known is null)
        {
            return all.PassUp<EffectiveAuthorization>();
        }

        // In the global tenant itself the roles held there are the ones read above, and without a global tenant there is nothing to add.
        if (known.FirstOrDefault(static tenant => tenant.IsGlobal) is not { } global || global.Id == tenantId)
        {
            return inTenant;
        }

        // A member of a tenant is a member of the global tenant only when a current membership row says so: the question token issuance and the tenant switch ask.
        var member = await access.ValidateTenantAccess(global.Id, person, cancellationToken).ConfigureAwait(false);
        if (!member.HasSucceeded(out var isMember))
        {
            return member.PassUp<EffectiveAuthorization>();
        }

        if (!isMember)
        {
            return inTenant;
        }

        var inGlobal = await permissions.Get(person, global.Id, orgId: null, cancellationToken).ConfigureAwait(false);
        return !inGlobal.HasSucceeded(out var platform) || platform is null
            ? inGlobal
            : Result<EffectiveAuthorization>.Succeeded(new EffectiveAuthorization(
                [.. held.Permissions.Union(platform.Permissions, StringComparer.OrdinalIgnoreCase)],
                [.. held.RoleNames.Union(platform.RoleNames, StringComparer.OrdinalIgnoreCase)],
                Earliest(held.ValidUntil, platform.ValidUntil)));
    }

    // The union is true only while both halves are: the earlier end, where no end is later than every end.
    private static DateTimeOffset? Earliest(DateTimeOffset? first, DateTimeOffset? second)
        => first is null || second < first ? second : first;
}
