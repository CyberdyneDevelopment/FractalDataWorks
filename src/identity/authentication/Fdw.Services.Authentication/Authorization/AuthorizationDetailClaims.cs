using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Fdw.Services.Authentication.Authorization;

/// <summary>
/// RFC 9396 <c>authorization_details</c> as claims (FDW-9648): one claim per detail, its value the detail's JSON object, typed JSON. That is the
/// shape a principal read from a bearer token carries the claim's array in, so a session's principal and an API key's principal carry it the
/// same way, and one reader serves all three.
/// </summary>
public static class AuthorizationDetailClaims
{
    /// <summary>The claim values of <paramref name="details"/>: one JSON object per detail.</summary>
    /// <param name="details">The details.</param>
    /// <returns>The values, in order.</returns>
    public static IReadOnlyList<string> Values(IReadOnlyList<AuthorizationDetail> details)
        => [.. details.Select(AuthorizationDetailsJson.WriteDetail)];

    /// <summary>The claims a principal carries <paramref name="details"/> in.</summary>
    /// <param name="details">The details.</param>
    /// <returns>One claim per detail.</returns>
    public static IReadOnlyList<Claim> Claims(IReadOnlyList<AuthorizationDetail> details)
        => [.. Values(details).Select(value => new Claim(ClaimDefinitions.authorization_details.Name, value, JsonClaimValueTypes.Json))];

    /// <summary>Reads details from claim values, each one detail's JSON object.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="values">The values.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The details, or the first that cannot be read.</returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21300, 21304)]
    public static Result<IReadOnlyList<AuthorizationDetail>> Read<TOwner>(IEnumerable<string> values, ILogger<TOwner> logger)
    {
        var details = new List<AuthorizationDetail>();
        foreach (var value in values)
        {
            var detail = AuthorizationDetailsJson.ReadDetail(value, logger);
            if (!detail.HasSucceeded(out var detailValue)) return detail.PassUp<IReadOnlyList<AuthorizationDetail>>();
            details.Add(detailValue!);
        }

        return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(details);
    }

    /// <summary>Reads the details a principal carries; none when it carries the claim not at all.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="principal">The principal.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The details, or the first that cannot be read.</returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21300, 21304)]
    public static Result<IReadOnlyList<AuthorizationDetail>> Read<TOwner>(ClaimsPrincipal principal, ILogger<TOwner> logger)
        => Read(principal.FindAll(ClaimDefinitions.authorization_details.Name).Select(claim => claim.Value), logger);
}
