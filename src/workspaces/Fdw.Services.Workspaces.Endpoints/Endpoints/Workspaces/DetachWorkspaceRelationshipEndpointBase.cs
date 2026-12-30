using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Removes a declared relationship from a workspace — removes one edge from its map.</summary>
/// <remarks>Soft-deletes the one row by its own id, not by re-saving the aggregate — see
/// <see cref="CreateWorkspaceRelationshipEndpointBase"/> for why.</remarks>
public abstract class DetachWorkspaceRelationshipEndpointBase : Endpoint<DetachWorkspaceRelationshipRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly ILogger<DetachWorkspaceRelationshipEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="DetachWorkspaceRelationshipEndpointBase"/> class.</summary>
    protected DetachWorkspaceRelationshipEndpointBase(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        ILogger<DetachWorkspaceRelationshipEndpointBase>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _logger = logger ?? NullLogger<DetachWorkspaceRelationshipEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspaces/{Name}/relationships/{RelationshipId}");
        // Signed in is the only gate: MayWrite decides, and the owner, a member whose role may change
        // the workspace, or a holder of workspaces:write each pass it (FDW-936).
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Remove a relationship from a workspace";
            s.Description = "Removes one edge from the workspace's map.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DetachWorkspaceRelationshipRequest req, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(req.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(workspace, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (workspaceValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DetachWorkspaceRelationshipEndpointBase>.DetachWorkspaceRelationshipDetachworkspacerelationshipNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var permitted = await _access.MayWrite(workspaceValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (permitted.IsFailure)
        {
            // A workspace the caller may not view answers exactly as a missing one does.
            if (WorkspaceAccessRefusals.Hides(permitted))
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DetachWorkspaceRelationshipEndpointBase>.DetachWorkspaceRelationshipNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            else
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Found in the workspace's composed relationships.
        var found = workspaceValue.Relationships.Where(x => x.Id == req.RelationshipId).ToList();
        if (found.Count == 0)
        {
            var notFound = Failure.From(WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), _logger, ResultDetails.Create("name", req.Name, "kind", "relationship", "id", req.RelationshipId.ToString()));
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(notFound, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Retired by its Id through the workspace service, never by saving the workspace without it: the relationships list is upsert-only and its
        // rows hang from the workspace's durable Id, so that save kept the row current and answered 204 for nothing (FDW-7093).
        var removed = await Resolve<IWorkspaceChildRetirement>().DetachRelationship(workspaceValue, found[0], ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
