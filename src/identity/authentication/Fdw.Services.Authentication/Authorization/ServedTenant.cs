using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Authorization;

/// <summary>
/// The tenant a user's credentials serve, apart from the tenant they act in (FDW-8366), carried as an RFC 9396 <c>tenant</c> authorization
/// detail since FDW-9652: <c>{"type":"tenant","identifiers":["&lt;tenant id&gt;"]}</c> in <c>authorization_details</c>. It replaces the
/// custom <c>audience</c> claim, which clashed with RFC 7519 <c>aud</c>.
/// </summary>
public static class ServedTenant
{
    /// <summary>The tenant detail a credential carries for the tenant its user serves.</summary>
    /// <param name="tenantId">The tenant the user serves.</param>
    /// <returns>The detail.</returns>
    public static AuthorizationDetail Detail(Guid tenantId)
        => new(AuthorizationDetailTypes.tenant.Name, [], [], [], [tenantId.ToString()], []);

    /// <summary>
    /// The tenant a principal serves: the identifier of its <c>tenant</c> detail, or none when it carries no tenant detail (a credential of a
    /// user who states none, or one issued before FDW-9652).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="principal">The principal.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The tenant, or none; a failure when the details cannot be read, or name more than one tenant or one that is not a tenant id.</returns>
    [ReturnsResultCodes(21308, 91010)]
    [ReturnsResultCodeRange(21300, 21304)]
    public static Result<Guid?> Of<TOwner>(ClaimsPrincipal principal, ILogger<TOwner> logger)
    {
        var details = AuthorizationDetailClaims.Read(principal, logger);
        if (!details.HasSucceeded(out var detailValues))
            return details.PassUp<Guid?>();

        var served = Served(detailValues!);
        if (served.Count == 0)
            return Result<Guid?>.NoValue();

        return served.Count == 1 && Guid.TryParse(served[0], out var tenantId)
            ? Result<Guid?>.Succeeded(tenantId)
            : Failure.From(AuthorizationDetailsLog<TOwner>.ServedTenantUnreadable(logger, string.Join(", ", served)));
    }

    // Every identifier of the tenant details, once each: a narrowed credential may carry the same tenant in two details.
    private static IReadOnlyList<string> Served(IReadOnlyList<AuthorizationDetail> details)
        => [.. details
            .Where(detail => string.Equals(detail.Type, AuthorizationDetailTypes.tenant.Name, StringComparison.Ordinal))
            .SelectMany(detail => detail.Identifiers)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
}
