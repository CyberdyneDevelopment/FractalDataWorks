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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IReadOnlyList<Guid>>> OfTenant(
        ITenantMembers members, IUserConfigurationProvider? users, Guid tenantId, CancellationToken cancellationToken)
    {
        var held = await members.OfTenant(tenantId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null || users is null)
            return held;

        var served = await users
            .Find<IUserImplementationConfiguration>(user => user.AudienceTenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (!served.HasSucceeded(out var servedValue) || servedValue is null)
            return served.PassUp<IReadOnlyList<Guid>>();

        return Result<IReadOnlyList<Guid>>.Succeeded([.. heldValue.Concat(servedValue.Select(user => user.Id)).Distinct()]);
    }

    // Every person is attempted, whatever happened to the one before. The failure holds each one's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> End(
        ITokenRevocationStore revocations, IReadOnlyList<Guid> people, CancellationToken cancellationToken)
    {
        var endedAt = DateTimeOffset.UtcNow;
        List<Result> notEnded = [];
        foreach (var userId in people)
        {
            var ended = await revocations.RevokeAll(userId, endedAt, cancellationToken).ConfigureAwait(false);
            // A cancel passes up whole, never as the failure below.
            if (ended.IsCancelled)
                return ended;

            if (!ended.IsSuccess)
                notEnded.Add(ended);
        }

        if (notEnded.Count > 0)
            return notEnded.Count == 1 ? notEnded[0] : Failure.Combine(notEnded);

        return Result.Succeeded();
    }
}
