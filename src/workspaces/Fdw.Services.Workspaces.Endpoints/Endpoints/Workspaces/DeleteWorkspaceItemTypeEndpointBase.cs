using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Takes a type of item off what a workspace may hold.</summary>
/// <remarks>Signed in is the only gate: the workspace's owner, a Steward of it or a holder of <c>workspaces:members</c> passes the policy behind <see cref="IWorkspaceContents"/>.</remarks>
public abstract class DeleteWorkspaceItemTypeEndpointBase : Endpoint<WorkspaceItemTypeRequest>
{
    private readonly IWorkspaceContents _contents;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DeleteWorkspaceItemTypeEndpointBase"/> class.</summary>
    /// <param name="contents">Changes what a workspace may hold and which roles it has.</param>
    /// <param name="logger">The logger.</param>
    protected DeleteWorkspaceItemTypeEndpointBase(
        IWorkspaceContents contents,
        ILogger<DeleteWorkspaceItemTypeEndpointBase>? logger = null)
    {
        _contents = contents;
        _logger = logger ?? NullLogger<DeleteWorkspaceItemTypeEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspaces/{Name}/item-types/{ItemType}");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Take a type of item off what a workspace may hold";
            s.Description = "Refused while the workspace holds an item of the type.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceItemTypeRequest req, CancellationToken ct)
    {
        var removed = await _contents.RemoveItemType(req.Name, req.ItemType, ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
