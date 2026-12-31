using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Authorization;

/// <summary>
/// What a credential carries of what its holder is granted (FDW-9648, RFC 9396 section 3): every granted detail when none is asked for, and
/// otherwise the asked-for ones, each covered by a granted detail. An asked-for detail no grant covers is refused with
/// <c>invalid_authorization_details</c>; it is never trimmed to fit.
/// </summary>
public static class AuthorizationDetailsGrant
{
    /// <summary>Narrows <paramref name="granted"/> to <paramref name="asked"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="granted">The details the holder is granted.</param>
    /// <param name="asked">The details asked for; none asks for everything granted.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The details to carry, or the refusal of the first asked-for detail no grant covers.</returns>
    [ReturnsResultCodes(21305)]
    public static Result<IReadOnlyList<AuthorizationDetail>> Narrow<TOwner>(
        IReadOnlyList<AuthorizationDetail> granted, IReadOnlyList<AuthorizationDetail> asked, ILogger<TOwner> logger)
    {
        if (asked.Count == 0)
        {
            AuthorizationDetailsLog<TOwner>.Carrying(logger, granted.Count, 0, granted.Count);
            return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(granted);
        }

        for (var index = 0; index < asked.Count; index++)
        {
            var detail = asked[index];
            if (!granted.Any(grant => Covers(grant, detail)))
                return Failure.From(AuthorizationDetailsLog<TOwner>.BeyondGrant(logger, index, detail.Type));
        }

        AuthorizationDetailsLog<TOwner>.Carrying(logger, asked.Count, asked.Count, granted.Count);
        return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(asked);
    }

    // Why a member must be carried exactly when the grant carries it: a grant that restricts a member (the tenant it names, the actions it
    // allows) is not covered by a detail that leaves the member out, since a reader takes an absent member as no restriction. A detail asking
    // for a member the grant does not carry asks for something the grant never stated. Values are compared exactly: a grant is not widened by case.
    private static bool Covers(AuthorizationDetail grant, AuthorizationDetail asked)
        => string.Equals(grant.Type, asked.Type, StringComparison.Ordinal)
            && AuthorizationDetailMembers.All().All(member =>
                (member.ValuesOf(asked).Count == 0) == (member.ValuesOf(grant).Count == 0)
                && member.ValuesOf(asked).All(value => member.ValuesOf(grant).Contains(value, StringComparer.Ordinal)));
}
