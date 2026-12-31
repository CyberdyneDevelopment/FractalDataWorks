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
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Detaches a resource from a workspace — removes one node from its map.</summary>
/// <remarks>Retires the one row by its attachment id through <see cref="IWorkspaceChildRetirement.DetachResource"/>, not by re-saving the aggregate:
/// the resource list is upsert-only, so a save without the row kept it current (FDW-7024).</remarks>
public abstract class DetachWorkspaceResourceEndpointBase : Endpoint<DetachWorkspaceResourceRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly ILogger<DetachWorkspaceResourceEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="DetachWorkspaceResourceEndpointBase"/> class.</summary>
    protected DetachWorkspaceResourceEndpointBase(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        ILogger<DetachWorkspaceResourceEndpointBase>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _logger = logger ?? NullLogger<DetachWorkspaceResourceEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspaces/{Name}/resources/{ResourceAttachmentId}");
        // Signed in is the only gate: MayWrite decides, and the owner, a member whose role may change
        // the workspace, or a holder of workspaces:write each pass it (FDW-936).
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Detach a resource from a workspace";
            s.Description = "Removes one node from the workspace's map.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DetachWorkspaceResourceRequest req, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(req.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(workspace, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (workspaceValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DetachWorkspaceResourceEndpointBase>.DetachWorkspaceResourceDetachworkspaceresourceNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Found in the workspace's composed resources: the row hangs from the workspace by its Id. What it is decides who may take it out; when it is not there, only a
        // caller who may view the workspace is told so.
        var found = workspaceValue.Resources.Where(x => x.Id == req.ResourceAttachmentId).ToList();
        var permitted = found.Count == 0
            ? await _access.MayView(workspaceValue, ct).ConfigureAwait(false)
            : await _access.MayManageItems(workspaceValue, found[0].ResourceType, ct).ConfigureAwait(false);
        if (permitted.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!permitted.IsSuccess)
        {
            // A workspace the caller may not view answers exactly as a missing one does.
            if (WorkspaceAccessRefusals.Hides(permitted))
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DetachWorkspaceResourceEndpointBase>.DetachWorkspaceResourceNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            else
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (found.Count == 0)
        {
            var notFound = Failure.From(WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), _logger, ResultDetails.Create("name", req.Name, "kind", "resource", "id", req.ResourceAttachmentId.ToString()));
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(notFound, HttpContext)).ConfigureAwait(false);
            return;
        }

        // A kind that must keep an owner refuses here, before its row is retired (FDW-11040).
        foreach (var keeper in Resolve<IEnumerable<IWorkspaceOwnershipKeeper>>())
        {
            var kept = await keeper.AdmitsDetach(workspaceValue, found[0], ct).ConfigureAwait(false);
            if (!kept.IsSuccess)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(kept, HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        // Retired by its Id through the workspace service, never by saving the workspace without it: the resource list is upsert-only and its
        // rows hang from the workspace's durable Id, so that save kept the row current and answered 204 for nothing (FDW-7024).
        // Detaching what the workspace owns releases it, which passes the owned item gate (FDW-8121).
        var retirement = Resolve<IWorkspaceChildRetirement>();
        // No package decides about a type this host does not have: a member's own right over the items is enough, and the gate refuses everyone else (FDW-10678).
        var byMember = ReferenceEquals(WorkspaceItemTypes.ByName(found[0].ResourceType), WorkspaceItemTypes.NotFound)
            ? await _access.ManagesAsMember(workspaceValue, found[0].ResourceType, ct).ConfigureAwait(false)
            : Result<bool>.Succeeded(false);
        if (!byMember.HasSucceeded(out var managesAsMember))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(byMember, HttpContext)).ConfigureAwait(false);
            return;
        }

        var detached = managesAsMember
            ? await retirement.DetachResource(workspaceValue, found[0], ct).ConfigureAwait(false)
            : await Resolve<IWorkspaceOwnedItemGate>().Release(
                workspaceValue, [found[0]], token => retirement.DetachResource(workspaceValue, found[0], token), ct).ConfigureAwait(false);
        if (!detached.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(detached, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
