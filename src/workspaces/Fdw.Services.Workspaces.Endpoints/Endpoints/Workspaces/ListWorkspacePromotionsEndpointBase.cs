using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists what a workspace received by promotion and what it handed on (FDW-8982): <c>GET /workspaces/{Name}/promotions</c>.</summary>
/// <remarks>A pure orchestrator over <see cref="IWorkspacePromotion.List"/>; viewing the workspace is decided there, by the access policy, and its refusal is answered unchanged.</remarks>
public abstract class ListWorkspacePromotionsEndpointBase : Endpoint<WorkspaceNameRequest, WorkspacePromotionsResponse>
{
    private readonly IWorkspacePromotion _promotion;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspacePromotionsEndpointBase"/> class.</summary>
    /// <param name="promotion">Reads the promotions.</param>
    protected ListWorkspacePromotionsEndpointBase(IWorkspacePromotion promotion) => _promotion = promotion;

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/workspaces/{Name}/promotions");
        // Signed in is the only gate: the service asks MayView of the workspace.
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "List a workspace's promotions";
            s.Description = "Returns the items promoted into the workspace and the items promoted out of it, newest first.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceNameRequest req, CancellationToken ct)
    {
        var listed = await _promotion.List(req.Name, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is not { } listing)
        {
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(listed, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(
            new WorkspacePromotionsResponse { Arrived = WorkspacePromotionDtos.From(listing.Arrived), Left = WorkspacePromotionDtos.From(listing.Left) }, ct).ConfigureAwait(false);
    }
}
