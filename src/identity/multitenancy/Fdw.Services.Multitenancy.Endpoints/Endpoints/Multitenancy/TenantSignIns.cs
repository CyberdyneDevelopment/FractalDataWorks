using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints;

// Ends the sign-ins of the people whose access a change to a tenant or an organization takes away (FDW-8406).
internal static class TenantSignIns
{
    // The tenant's members, and the users whose sign-ins are served this tenant's resources. A host without the users domain has no such
    // users. A member of the global tenant who may switch into every tenant is not one of them.
    internal static async Task<IGenericResult<IReadOnlyList<Guid>>> OfTenant(
        ITenantMembers members, IUserConfigurationProvider? users, Guid tenantId, CancellationToken cancellationToken)
    {
        var held = await members.OfTenant(tenantId, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure || held.Value is null || users is null)
            return held;

        var served = await users
            .Find<IUserImplementationConfiguration>(user => user.AudienceTenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (served.IsFailure || served.Value is null)
            return served.ToNewResult<IReadOnlyList<Guid>>();

        return GenericResult<IReadOnlyList<Guid>>.Success([.. held.Value.Concat(served.Value.Select(user => user.Id)).Distinct()]);
    }

    // Every person is attempted, whatever happened to the one before. The failure is the first one's.
    internal static async Task<IGenericResult> End(
        ITokenRevocationStore revocations, IReadOnlyList<Guid> people, CancellationToken cancellationToken)
    {
        var endedAt = DateTimeOffset.UtcNow;
        IGenericResult? firstFailure = null;
        foreach (var userId in people)
        {
            var ended = await revocations.RevokeAll(userId, endedAt, cancellationToken).ConfigureAwait(false);
            if (ended.IsFailure)
                firstFailure ??= ended;
        }

        return firstFailure ?? GenericResult.Success();
    }
}
