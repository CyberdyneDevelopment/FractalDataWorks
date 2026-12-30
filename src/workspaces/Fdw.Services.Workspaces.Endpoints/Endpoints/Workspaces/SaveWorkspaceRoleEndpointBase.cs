using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Adds a role to a workspace, or changes one it has.</summary>
/// <remarks>Signed in is the only gate: the workspace's owner, a Steward of it or a holder of <c>workspaces:members</c> passes the policy behind <see cref="IWorkspaceContents"/>.</remarks>
public abstract class SaveWorkspaceRoleEndpointBase : Endpoint<SaveWorkspaceRoleRequest, WorkspaceRoleDto>
{
    private readonly IWorkspaceContents _contents;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="SaveWorkspaceRoleEndpointBase"/> class.</summary>
    /// <param name="contents">Changes what a workspace may hold and which roles it has.</param>
    /// <param name="logger">The logger.</param>
    protected SaveWorkspaceRoleEndpointBase(
        IWorkspaceContents contents,
        ILogger<SaveWorkspaceRoleEndpointBase>? logger = null)
    {
        _contents = contents;
        _logger = logger ?? NullLogger<SaveWorkspaceRoleEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/workspaces/{Name}/roles");
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Save a role of a workspace";
            s.Description = "Adds a role to the workspace, or changes the one of that name to what is stated. Returns the role.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SaveWorkspaceRoleRequest req, CancellationToken ct)
    {
        var stated = new StatedRole(req.Role, req.Rank, req.MayChangeWorkspace, req.MayManageMembers, [.. req.Rights.Select(WorkspaceTemplateMapper.Stated)]);
        var saved = await _contents.SaveRole(req.Name, stated, ct).ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue) || savedValue is not { } workspace)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(saved, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(WorkspaceResponseMapper.ToRole(workspace, WorkspaceRoles.ByName(workspace, req.Role)), ct).ConfigureAwait(false);
    }
}
