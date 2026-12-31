using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Identity.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints;

/// <summary>
/// Base endpoint for querying identities: <c>POST /identities/query</c>.
/// </summary>
/// <remarks>
/// The identities list, asked for by filter, order, page and field. It answers from the identities domain table,
/// so no identity is composed and no credential is read. The policy is the list's own, <c>identities:read</c>. The
/// fields it accepts are declared by the endpoint that registers it
/// (<see cref="QueryDomainEndpointBase{TDomain}.QueryableFields"/>).
/// </remarks>
public abstract class QueryIdentitiesEndpointBase : QueryDomainEndpointBase<DomainConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QueryIdentitiesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="identityProvider">Reads the page from the identities domain table.</param>
    protected QueryIdentitiesEndpointBase(ILogger<QueryIdentitiesEndpointBase> logger, IIdentityServiceConfigurationProvider identityProvider)
        : base(logger, identityProvider)
    {
    }

    /// <summary>Gets the resource name used for the route and the default policy: <c>/identities/query</c>, <c>identities:read</c>.</summary>
    protected override string ResourceName => "identities";

    /// <summary>Holds every query to the identities of the tenants the caller reaches (FDW-9266).</summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The tenant term of the caller's reach, no term for a caller who reaches every tenant, or the refusal of a caller who reaches none.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<IFilterExpression?>> ScopeFilterForCaller(CancellationToken ct)
    {
        var reach = await IdentityReach.Of(HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IFilterExpression?>();

        return reachValue!.Reached((IFilterExpression?)null) is { } reached
            ? Result<IFilterExpression?>.Succeeded(reached)
            : Result<IFilterExpression?>.NoValue();
    }
}
