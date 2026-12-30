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

/// <summary>Removes a member from a workspace.</summary>
/// <remarks>Soft-deletes the one row by its own id, not by re-saving the aggregate — see
/// <see cref="AddWorkspaceMemberEndpointBase"/> for why.</remarks>
public abstract class RemoveWorkspaceMemberEndpointBase : Endpoint<RemoveWorkspaceMemberRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly ILogger<RemoveWorkspaceMemberEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="RemoveWorkspaceMemberEndpointBase"/> class.</summary>
    protected RemoveWorkspaceMemberEndpointBase(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        ILogger<RemoveWorkspaceMemberEndpointBase>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _logger = logger ?? NullLogger<RemoveWorkspaceMemberEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/workspaces/{Name}/members/{MemberId}");
        // Signed in is the only gate: MayManageRole decides, for the role the member holds -- the owner,
        // a member whose role manages members and ranks at or above it, or a holder of
        // workspaces:members (FDW-1071). The owner's own membership is never removed.
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Remove a member from a workspace";
            s.Description = "Revokes a user's or role's membership of the workspace.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(RemoveWorkspaceMemberRequest req, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(req.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(workspace, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (workspaceValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<RemoveWorkspaceMemberEndpointBase>.RemoveWorkspaceMemberWorkspacememberNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var permitted = await _access.MayManageMembers(workspaceValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (permitted.IsFailure)
        {
            // A workspace the caller may not view answers exactly as a missing one does.
            if (WorkspaceAccessRefusals.Hides(permitted))
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<RemoveWorkspaceMemberEndpointBase>.RemoveWorkspaceMemberNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            else
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(permitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Found in the workspace's composed members.
        var found = workspaceValue.Members.Where(x => x.Id == req.MemberId).ToList();
        if (found.Count == 0)
        {
            var notFound = Failure.From(WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), _logger, ResultDetails.Create("name", req.Name, "kind", "member", "id", req.MemberId.ToString()));
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(notFound, HttpContext)).ConfigureAwait(false);
            return;
        }

        var removable = await MayRemove(workspaceValue, found[0], ct).ConfigureAwait(false);
        if (!removable.IsSuccess)
        {
            // Mapped whole, so a refusal that carries its reason (the owner guard) reaches the caller with it.
            var (statusCode, problem) = ResultHttpStatusMapper.Map(removable, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        // Retired by its Id through the workspace service, never by saving the workspace without it: the members list is upsert-only and its
        // rows hang from the workspace's durable Id, so that save kept the row current and answered 204 for nothing (FDW-7093).
        var removed = await Resolve<IWorkspaceChildRetirement>().RemoveMember(workspaceValue, found[0], ct).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(removed, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }

    // Within the caller's rank, and never the owner's own membership.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayRemove(IWorkspaceImplementationConfiguration workspace, WorkspaceMemberConfiguration member, CancellationToken ct)
    {
        var permitted = await _access.MayManageRole(workspace, WorkspaceMemberRoles.ByName(member.MemberRole), ct).ConfigureAwait(false);
        return !permitted.IsSuccess ? permitted : WorkspaceOwnerMembership.MayRemove(workspace, member, _logger);
    }
}
