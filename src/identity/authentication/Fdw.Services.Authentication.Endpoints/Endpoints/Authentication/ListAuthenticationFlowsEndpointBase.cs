using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Endpoints;

/// <summary>
/// Generic base endpoint listing every configured sign-in flow and who may use it (GET /auth/flows).
/// </summary>
/// <remarks>
/// Lists switched-off and broken flows too, unlike the anonymous provider list a login screen reads:
/// those are the flows an administrator needs to see. Reading them needs <c>settings/server:read</c>.
/// </remarks>
public abstract class ListAuthenticationFlowsEndpointBase : EndpointWithoutRequest<IReadOnlyList<AuthenticationFlowResponse>>
{
    private readonly IAuthenticationFlowSearch _flows;
    private readonly ILogger<ListAuthenticationFlowsEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="ListAuthenticationFlowsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="flows">Reads the flows a request selects, searched in the query that reads them (FDW-8147).</param>
    protected ListAuthenticationFlowsEndpointBase(ILogger<ListAuthenticationFlowsEndpointBase> logger, IAuthenticationFlowSearch flows)
    {
        _logger = logger;
        _flows = flows;
    }

    /// <summary>Gets the RBAC policy required by this endpoint. Defaults to "settings/server:read".</summary>
    protected virtual string ReadPolicy => "settings/server:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/auth/flows");
        Policies(ReadPolicy);
        Summary(s =>
        {
            s.Summary = "List sign-in flows";
            s.Description = "Every configured sign-in flow: whether it is switched on and served, the methods it proves, and the permission a user must hold to use it. " +
                "?q= finds text in the name and the description, as far as the DescriptionSearchReach setting reaches, in the one query that reads the flows; " +
                "?match= says how the text is compared; ?id= keeps those ids.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or further configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        var flows = await Selected(ct).ConfigureAwait(false);
        if (!flows.HasSucceeded(out var flowsValue) || flowsValue is null)
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(flows, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        AuthenticationEndpointLog<ListAuthenticationFlowsEndpointBase>.FlowsListed(_logger, flowsValue.Count);
        await Send.OkAsync([.. flowsValue.Select(AuthenticationFlowResponse.From)], ct).ConfigureAwait(false);
    }

    // The flows the request selects; a search the request states wrongly is refused before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<AuthenticationFlowState>>> Selected(CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, _logger);
        return !search.HasSucceeded(out var searchValue) || searchValue is not { } asked
            ? search.PassUp<IReadOnlyList<AuthenticationFlowState>>()
            : await _flows.Get(asked.Ids, asked.Search, ct).ConfigureAwait(false);
    }
}
