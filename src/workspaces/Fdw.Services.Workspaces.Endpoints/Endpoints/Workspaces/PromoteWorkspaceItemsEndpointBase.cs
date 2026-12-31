using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Promotes finished items from a Data Development workspace into a Permanent one, in one move (FDW-8982): <c>POST /workspaces/{Name}/promotions</c>.</summary>
/// <remarks>
/// A pure orchestrator: it hands the request to <see cref="IWorkspacePromotion"/>, which judges the whole set, writes it in one unit and records it, and answers what that
/// answers. Every refusal comes back with its own code and its status (the number's ten-thousands), the access policy's own 403 or 404 unchanged. Who may promote is decided by
/// the service, which asks <c>MayWrite</c> of both workspaces, so a platform permission is not the gate in front of it.
/// </remarks>
public abstract class PromoteWorkspaceItemsEndpointBase : Endpoint<PromoteWorkspaceItemsRequest, PromoteWorkspaceItemsResponse>
{
    private readonly IWorkspacePromotion _promotion;

    /// <summary>Initializes a new instance of the <see cref="PromoteWorkspaceItemsEndpointBase"/> class.</summary>
    /// <param name="promotion">Promotes the items.</param>
    protected PromoteWorkspaceItemsEndpointBase(IWorkspacePromotion promotion) => _promotion = promotion;

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/workspaces/{Name}/promotions");
        // Signed in is the only gate: the service asks MayWrite of the source and of the target.
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Promote items from a workspace into another";
            s.Description = "Moves the named data sets and data stores into the target workspace in one unit, records each, and refuses the whole set when any item is refused.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(PromoteWorkspaceItemsRequest req, CancellationToken ct)
    {
        var promoted = await _promotion.Promote(
            req.Name, new PromotionRequest(req.Target, [.. req.Items.Select(item => new PromotionItemRequest(item.Kind, item.Id))]), ct).ConfigureAwait(false);
        if (!promoted.HasSucceeded(out var promotedValue) || promotedValue is not { } records)
        {
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(promoted, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new PromoteWorkspaceItemsResponse { Promotions = WorkspacePromotionDtos.From(records) }, ct).ConfigureAwait(false);
    }
}
