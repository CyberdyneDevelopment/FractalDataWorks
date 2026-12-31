using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Removes a role from a workspace.</summary>
/// <remarks>Signed in is the only gate: the workspace's owner, a Steward of it or a holder of <c>workspaces:members</c> passes the policy behind <see cref="IWorkspaceContents"/>.</remarks>
public abstract class DeleteWorkspaceRoleEndpointBase : Endpoint<WorkspaceRoleRequest>
{
    private readonly IWorkspaceContents _contents;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DeleteWorkspaceRoleEndpointBase"/> class.</summary>
    /// <param name="contents">Changes what a workspace may hold and which roles it has.</param>
    /// <param name="logger">The logger.</param>
    protected DeleteWorkspaceRoleEndpointBase(
        IWorkspaceContents contents,
        ILogger<DeleteWorkspaceRoleEndpointBase>? logger = null)
    {
        _contents = contents;
        _logger = logger ?? NullLogger<DeleteWorkspaceRoleEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspaces/{Name}/roles/{Role}");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Remove a role from a workspace";
            s.Description = "Removes the role. Refused while a member holds it, someone has asked to join with it or whoever joins is given it.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(WorkspaceRoleRequest req, CancellationToken ct)
    {
        var removed = await _contents.RemoveRole(req.Name, req.Role, ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
