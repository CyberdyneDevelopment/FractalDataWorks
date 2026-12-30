using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Results;
using Fdw.Claims.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Resolves the account a <c>{IdOrName}</c> route segment names.
/// </summary>
/// <remarks>
/// One resolver, because every route scoped to an account has to answer the same three spellings:
/// a Guid id, a username, and <c>me</c> — the caller's own account. Leaving <c>me</c> to each
/// endpoint means a console has to know which routes accept it, which is exactly the kind of
/// difference nobody documents and everybody trips over.
/// </remarks>
public static class UserRouteTarget
{
    /// <summary>The route segment meaning "the calling account".</summary>
    public const string Self = "me";

    /// <summary>
    /// Reads the account the route names, resolving <c>me</c> against the caller's own subject.
    /// </summary>
    /// <param name="provider">Reads accounts.</param>
    /// <param name="caller">The calling principal.</param>
    /// <param name="idOrName">The route segment: a Guid id, a username, or <c>me</c>.</param>
    /// <param name="logger">The logger a refusal this method makes writes its line to.</param>
    /// <param name="ct">Propagated cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IUserImplementationConfiguration>> Resolve(
        IUserConfigurationProvider provider, ClaimsPrincipal caller, string idOrName, ILogger logger, CancellationToken ct)
    {
        if (string.Equals(idOrName, Self, StringComparison.OrdinalIgnoreCase))
        {
            return CallerClaims.TryGetUserId(caller, out var callerId)
                ? provider.Get(callerId, ct)
                : Task.FromResult<Result<IUserImplementationConfiguration>>(Failure.From(UserResultCodes.ByName("UserNotFound"), logger));
        }

        return Guid.TryParse(idOrName, out var requestedId)
            ? provider.Get(requestedId, ct)
            : provider.Get(idOrName, ct);
    }
}
