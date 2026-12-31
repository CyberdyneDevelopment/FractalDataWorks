using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Changes the roles and the item types of a workspace, once the access policy has allowed the caller to.</summary>
public sealed class WorkspaceContents : IWorkspaceContents
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IWorkspaceOwnedItemGate _gate;
    private readonly IWorkspaceChildRetirement _retirement;
    private readonly IWorkspaceItems _items;
    private readonly WorkspaceItemTypeLimit _limit;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceContents"/> class.</summary>
    /// <param name="workspaces">Reads and saves workspaces.</param>
    /// <param name="access">Decides who may change the roles.</param>
    /// <param name="gate">What a grant of standing in a workspace that owns items passes.</param>
    /// <param name="retirement">Retires a row of the workspace.</param>
    /// <param name="items">Tells whether a workspace holds an item of a type.</param>
    /// <param name="settings">Reads the item types a tenant lets its workspaces hold.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceContents(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceOwnedItemGate gate,
        IWorkspaceChildRetirement retirement,
        IWorkspaceItems items,
        IInheritedSettings settings,
        ILogger<WorkspaceContents>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _gate = gate;
        _retirement = retirement;
        _items = items;
        _logger = logger ?? NullLogger<WorkspaceContents>.Instance;
        _limit = new WorkspaceItemTypeLimit(settings, _logger);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IWorkspaceImplementationConfiguration>> SaveRole(string workspaceName, StatedRole role, CancellationToken cancellationToken = default)
    {
        var found = await Manageable(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace) return found;

        var valid = WorkspaceContentRules.Role(workspace.Name, role, _logger);
        if (!valid.IsSuccess) return valid.PassUp<IWorkspaceImplementationConfiguration>();
        if (role.MayManageMembers && string.Equals(workspace.AutoApproveRole, role.Name, StringComparison.Ordinal))
            return Invalid(workspace, role.Name, "whoever joins the workspace is given it, so it cannot manage members");

        var existing = WorkspaceRoles.Current(workspace).FirstOrDefault(known => string.Equals(known.Name, role.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null && !string.Equals(existing.Name, role.Name, StringComparison.Ordinal))
            return Invalid(workspace, role.Name, $"the workspace has a role named '{existing.Name}'");

        var saved = existing is not null && WorkspaceRoles.GivesMore(WorkspaceRoles.ByName(workspace, existing.Name), Proposed(role))
            ? await _gate.Admit(workspace, WorkspaceStandingGrant.RoleChanged(role.Name), token => Save(workspace, existing, role, token), cancellationToken).ConfigureAwait(false)
            : await Save(workspace, existing, role, cancellationToken).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveRole(string workspaceName, string role, CancellationToken cancellationToken = default)
    {
        var found = await Manageable(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace) return found.PassUp();

        var existing = WorkspaceRoles.Current(workspace).FirstOrDefault(known => string.Equals(known.Name, role, StringComparison.Ordinal));
        if (existing is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), _logger, ResultDetails.Create("name", workspace.Name, "kind", "role", "id", role));
        }

        var reason = InUse(workspace, role);
        return reason is null
            ? await _retirement.RemoveRole(workspace, existing, cancellationToken).ConfigureAwait(false)
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceRoleInUse"), _logger, ResultDetails.Create("name", workspace.Name, "role", role, "reason", reason));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IWorkspaceImplementationConfiguration>> AllowItemType(
        string workspaceName, string itemType, CancellationToken cancellationToken = default)
    {
        var found = await Manageable(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace) return found;

        var known = WorkspaceContentRules.ItemType(workspace.Name, itemType, _logger);
        if (!known.HasSucceeded(out var knownValue) || knownValue is not { } allowed) return known.PassUp<IWorkspaceImplementationConfiguration>();
        if (WorkspaceItemAllowance.Holds(workspace, allowed)) return found;

        if (workspace.TenantId is not { } tenantId)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), _logger, ResultDetails.Create("name", workspace.Name, "reason", "the workspace states no tenant"));
        }

        var limited = await _limit.Check(workspace.Name, tenantId, [allowed.Name], cancellationToken).ConfigureAwait(false);
        if (!limited.IsSuccess) return limited.PassUp<IWorkspaceImplementationConfiguration>();

        workspace.ItemTypes.Add(new WorkspaceItemTypeConfiguration { Id = Guid.CreateVersion7(), Name = allowed.Name, CreateDate = DateTimeOffset.UtcNow });
        var saved = await Update(workspace, cancellationToken).ConfigureAwait(false);
        return !saved.IsSuccess ? saved.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveItemType(string workspaceName, string itemType, CancellationToken cancellationToken = default)
    {
        var found = await Manageable(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace) return found.PassUp();

        var held = workspace.ItemTypes.FirstOrDefault(row => row.IsCurrent && !row.IsDeleted && string.Equals(row.Name, itemType, StringComparison.Ordinal));
        if (held is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), _logger, ResultDetails.Create("name", workspace.Name, "kind", "item type", "id", itemType));
        }

        // A type this host no longer has can be taken off; nothing here can tell whether an item of it is left, and none can be reached.
        if (WorkspaceContentRules.MayHold(itemType))
        {
            var any = await _items.HoldsAny(workspace, itemType, cancellationToken).ConfigureAwait(false);
            if (!any.HasSucceeded(out var anyValue)) return any.PassUp();
            if (anyValue)
            {
                return Failure.From(
                    WorkspacesResultCodes.ByName("WorkspaceItemTypeInUse"), _logger, ResultDetails.Create("name", workspace.Name, "itemType", itemType));
            }
        }

        return await _retirement.RemoveItemType(workspace, held, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IWorkspaceImplementationConfiguration>> Manageable(string name, CancellationToken cancellationToken)
    {
        var found = await _workspaces.Get(name, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found;
        if (foundValue is not { } workspace) return WorkspaceAccessRefusals.Absent<IWorkspaceImplementationConfiguration>(name, _logger);

        var permitted = await _access.MayManageRoles(workspace, cancellationToken).ConfigureAwait(false);
        return !permitted.IsSuccess ? permitted.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    // The rights that are no longer stated go first: until the save, the role may do less than was asked and never more.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Save(
        IWorkspaceImplementationConfiguration workspace, WorkspaceRoleConfiguration? existing, StatedRole role, CancellationToken cancellationToken)
    {
        foreach (var right in WorkspaceRoles.RightsOf(workspace, role.Name))
        {
            if (role.Rights.Any(stated => string.Equals(stated.ItemType, right.ItemType, StringComparison.Ordinal))) continue;

            var removed = await _retirement.RemoveRoleRight(workspace, right, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess) return removed;
        }

        var row = existing;
        if (row is null)
        {
            row = new WorkspaceRoleConfiguration { Id = Guid.CreateVersion7(), Name = role.Name, CreateDate = DateTimeOffset.UtcNow };
            workspace.Roles.Add(row);
        }

        row.Rank = role.Rank;
        row.MayChangeWorkspace = role.MayChangeWorkspace;
        row.MayManageMembers = role.MayManageMembers;
        row.ModifyDate = DateTimeOffset.UtcNow;
        foreach (var stated in role.Rights)
            Set(workspace, role.Name, stated);

        return await Update(workspace, cancellationToken).ConfigureAwait(false);
    }

    private static void Set(IWorkspaceImplementationConfiguration workspace, string role, StatedRoleRight stated)
    {
        var row = WorkspaceRoles.RightsOf(workspace, role).FirstOrDefault(right => string.Equals(right.ItemType, stated.ItemType, StringComparison.Ordinal));
        if (row is null)
        {
            row = Row(role, stated.ItemType);
            workspace.RoleRights.Add(row);
        }

        row.MayView = stated.Rights.MayView;
        row.MayRead = stated.Rights.MayRead;
        row.MayAdd = stated.Rights.MayAdd;
        row.MayManage = stated.Rights.MayManage;
        row.ModifyDate = DateTimeOffset.UtcNow;
    }

    private static WorkspaceRoleRightConfiguration Row(string role, string itemType) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = string.Concat(role, "/", itemType),
        RoleName = role,
        ItemType = itemType,
        CreateDate = DateTimeOffset.UtcNow,
    };

    // The role as it would be, to compare with the role as it is.
    private static StatedWorkspaceRole Proposed(StatedRole role) => new(
        new WorkspaceRoleConfiguration { Name = role.Name, Rank = role.Rank, MayChangeWorkspace = role.MayChangeWorkspace, MayManageMembers = role.MayManageMembers },
        [.. role.Rights.Select(stated =>
        {
            var row = Row(role.Name, stated.ItemType);
            (row.MayView, row.MayRead, row.MayAdd, row.MayManage) = (stated.Rights.MayView, stated.Rights.MayRead, stated.Rights.MayAdd, stated.Rights.MayManage);
            return row;
        })]);

    private static string? InUse(IWorkspaceImplementationConfiguration workspace, string role)
    {
        if (workspace.Members.Any(member => member.IsCurrent && !member.IsDeleted && string.Equals(member.MemberRole, role, StringComparison.Ordinal)))
            return "a member holds it";
        if (workspace.MembershipRequests.Any(request => string.Equals(request.Status, "Pending", StringComparison.Ordinal)
                && string.Equals(request.RequestedRole, role, StringComparison.Ordinal)))
            return "someone has asked to join with it";

        return string.Equals(workspace.AutoApproveRole, role, StringComparison.Ordinal) ? "whoever joins the workspace is given it" : null;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Update(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
        => _workspaces.Update(workspace, workspace.Domain, workspace.Implementation, workspace.Name, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IWorkspaceImplementationConfiguration> Invalid(IWorkspaceImplementationConfiguration workspace, string role, string reason)
        => Failure.From(
            WorkspacesResultCodes.ByName("WorkspaceRoleInvalid"), _logger, ResultDetails.Create("name", workspace.Name, "role", role, "reason", reason));
}
