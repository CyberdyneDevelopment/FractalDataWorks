using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Changes the role a member holds on a workspace.</summary>
/// <remarks>
/// Version-on-write through the workspace aggregate's save, same as
/// <see cref="UpdateWorkspaceRelationshipEndpointBase"/>, carrying every other column forward from
/// the loaded row so only MemberRole and ModifyDate move. FDW-798 means the row's true CreateDate is
/// currently lost on this save regardless of what this endpoint sets -- filed, not fixed here.
/// </remarks>
public abstract class UpdateWorkspaceMemberRoleEndpointBase
    : CrudUpdateEndpointBase<UpdateWorkspaceMemberRoleRequest, WorkspaceMemberDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    // Set by FindForUpdate, read by Update -- both run within the same request via
    // CrudUpdateEndpointBase.HandleAsync, in that order, on a per-request endpoint instance.
    private WorkspaceMemberConfiguration? _existing;
    private IWorkspaceImplementationConfiguration? _workspace;

    /// <summary>Initializes a new instance of the <see cref="UpdateWorkspaceMemberRoleEndpointBase"/> class.</summary>
    protected UpdateWorkspaceMemberRoleEndpointBase(
        ILogger<UpdateWorkspaceMemberRoleEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="IWorkspaceAccessPolicy.MayManageRole"/> decides, for the role the member holds and the
    /// role it would hold: a caller changes only memberships at or below their own rank, to a role at or
    /// below it (FDW-1071). The owner's own membership is never demoted.
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/members/{MemberId}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Change a member's role";

    /// <inheritdoc />
    protected override string EndpointDescription => "Changes the role a member holds on the workspace.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateWorkspaceMemberRoleRequest request)
        => request.MemberId.ToString();

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceMemberDto?>> FindForUpdate(
        UpdateWorkspaceMemberRoleRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<WorkspaceMemberDto?>();
        if (workspaceValue is null) return Result<WorkspaceMemberDto?>.NoValue();

        var permitted = await _access.MayManageMembers(workspaceValue, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceMemberDto?>();

        // Found in the workspace's composed members. The aggregate is kept for the write: the change
        // is saved with the workspace, which writes its children under the workspace's current row.
        _workspace = workspaceValue;
        _existing = workspaceValue.Members.FirstOrDefault(x => x.Id == request.MemberId);
        return _existing is null ? Result<WorkspaceMemberDto?>.NoValue() : Result<WorkspaceMemberDto?>.Succeeded(ToDto(_existing));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceMemberDto>> Update(
        UpdateWorkspaceMemberRoleRequest request, WorkspaceMemberDto existing, CancellationToken ct)
    {
        // FindForUpdate always runs before Update in CrudUpdateEndpointBase.HandleAsync, and a null
        // _existing there already short-circuits to 404 before Update is ever called.
        var row = _existing!;

        var newRole = WorkspaceRoles.ByName(_workspace!, request.MemberRole);
        if (!WorkspaceRoles.IsKnown(newRole))
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), Logger, ResultDetails.Create("name", request.Name, "field", "memberRole", "value", request.MemberRole));
        }

        var permitted = await MayMove(row, newRole, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceMemberDto>();

        // A role that stands higher than the one held gives standing, which passes the owned item gate, asked before the role is changed (FDW-8121).
        var saved = WorkspaceRoles.GivesMore(WorkspaceRoles.ByName(_workspace!, row.MemberRole), newRole)
            ? await Resolve<IWorkspaceOwnedItemGate>().Admit(
                _workspace!, WorkspaceStandingGrant.RoleRaised(row.SubjectType, row.SubjectId, request.MemberRole),
                token => Save(row, request.MemberRole, token), ct).ConfigureAwait(false)
            : await Save(row, request.MemberRole, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<WorkspaceMemberDto>();

        return Result<WorkspaceMemberDto>.Succeeded(ToDto(row));
    }

    // row is the instance inside the aggregate's Members, so saving the aggregate carries the change.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Save(WorkspaceMemberConfiguration row, string role, CancellationToken ct)
    {
        row.MemberRole = role;
        // Why stamped here: ConfigurationSaveCommand's insert writes every mapped
        // column explicitly, same as the create/attach sites (FDW-793) -- CreateDate is left as the
        // value already on `row`, though FDW-798 means that value is dropped regardless of what it
        // is (the save excludes it from the insert unconditionally), not just here.
        row.ModifyDate = DateTimeOffset.UtcNow;
        return await _workspaces.Update(_workspace!, _workspace!.Domain, _workspace.Implementation, _workspace.Name, ct).ConfigureAwait(false);
    }

    // Both ends of the move are inside the caller's rank, and the owner's own membership stays Owner.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayMove(WorkspaceMemberConfiguration row, IWorkspaceRole newRole, CancellationToken ct)
    {
        var from = await _access.MayManageRole(_workspace!, WorkspaceRoles.ByName(_workspace!, row.MemberRole), ct).ConfigureAwait(false);
        if (!from.IsSuccess) return from;

        var to = await _access.MayManageRole(_workspace!, newRole, ct).ConfigureAwait(false);
        return !to.IsSuccess ? to : WorkspaceOwnerMembership.MayChange(_workspace!, row, newRole, Logger);
    }

    private static WorkspaceMemberDto ToDto(WorkspaceMemberConfiguration member) => new()
    {
        Id = member.Id,
        SubjectType = member.SubjectType,
        SubjectId = member.SubjectId,
        MemberRole = member.MemberRole,
        State = member.State,
        JoinedAt = member.JoinedAt,
    };
}
