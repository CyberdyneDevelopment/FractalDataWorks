using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lets a workspace hold items of a type.</summary>
/// <remarks>Signed in is the only gate: the workspace's owner, a Steward of it or a holder of <c>workspaces:members</c> passes the policy behind <see cref="IWorkspaceContents"/>.</remarks>
public abstract class AllowWorkspaceItemTypeEndpointBase : Endpoint<WorkspaceItemTypeRequest>
{
    private readonly IWorkspaceContents _contents;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="AllowWorkspaceItemTypeEndpointBase"/> class.</summary>
    /// <param name="contents">Changes what a workspace may hold and which roles it has.</param>
    /// <param name="logger">The logger.</param>
    protected AllowWorkspaceItemTypeEndpointBase(
        IWorkspaceContents contents,
        ILogger<AllowWorkspaceItemTypeEndpointBase>? logger = null)
    {
        _contents = contents;
        _logger = logger ?? NullLogger<AllowWorkspaceItemTypeEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/workspaces/{Name}/item-types/{ItemType}");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Let a workspace hold a type of item";
            s.Description = "The workspace may hold items of the type from now on. Answers the same when it already could.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceItemTypeRequest req, CancellationToken ct)
    {
        var allowed = await _contents.AllowItemType(req.Name, req.ItemType, ct).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(allowed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
